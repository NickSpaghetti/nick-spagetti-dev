using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using NickSpaghetti.Web.Configuration;

namespace NickSpaghetti.Web.DataAccess;

public sealed class LibSqlConnectionFactory : IDbConnectionFactory
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly Uri _pipelineUri;
    private readonly string? _authToken;

    public LibSqlConnectionFactory(IHttpClientFactory httpClientFactory, IOptions<DatabaseOptions> options)
    {
        DatabaseOptions dbOptions = options.Value;
        _httpClientFactory = httpClientFactory;
        string normalized = dbOptions.DatabaseUrl
            .Replace("libsql://", "https://", StringComparison.OrdinalIgnoreCase)
            .TrimEnd('/');
        _pipelineUri = new Uri($"{normalized}/v2/pipeline");
        _authToken = string.IsNullOrWhiteSpace(dbOptions.AuthToken) ? null : dbOptions.AuthToken;
    }

    public ValueTask<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<DbConnection>(
            new HranaDbConnection(_httpClientFactory.CreateClient(HttpClientNames.LibSql), _pipelineUri, _authToken, cancellationToken));
}

internal sealed class HranaDbConnection(
    HttpClient httpClient,
    Uri pipelineUri,
    string? authToken,
    CancellationToken connectionCancellationToken) : DbConnection
{
    private ConnectionState _state = ConnectionState.Open;

    [AllowNull]
    public override string ConnectionString { get; set; } = pipelineUri.ToString();
    public override string Database => "libsql";
    public override string DataSource => pipelineUri.Host;
    public override string ServerVersion => "hrana-2";
    public override ConnectionState State => _state;

    public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
    public override void Close() => _state = ConnectionState.Closed;
    public override void Open() => _state = ConnectionState.Open;
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
    protected override DbCommand CreateDbCommand() =>
        new HranaDbCommand(this, httpClient, pipelineUri, authToken, connectionCancellationToken);
}

internal sealed class HranaDbCommand(
    HranaDbConnection connection,
    HttpClient httpClient,
    Uri pipelineUri,
    string? authToken,
    CancellationToken connectionCancellationToken) : DbCommand
{
    private readonly HranaParameterCollection _parameters = [];
    private DbConnection? _connection = connection;

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;
    public override int CommandTimeout { get; set; } = 30;
    public override CommandType CommandType { get; set; } = CommandType.Text;
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    protected override DbConnection? DbConnection { get => _connection; set => _connection = value; }
    protected override DbParameterCollection DbParameterCollection => _parameters;
    protected override DbTransaction? DbTransaction { get; set; }

    public override void Cancel() { }
    public override void Prepare() { }
    protected override DbParameter CreateDbParameter() => new HranaDbParameter();

    public override int ExecuteNonQuery() => ExecuteNonQueryAsync(CancellationToken.None).GetAwaiter().GetResult();

    public override async Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
    {
        HranaExecuteResult result = await ExecutePipelineAsync(cancellationToken).ConfigureAwait(false);
        return (int)result.AffectedRowCount;
    }

    public override object? ExecuteScalar() => ExecuteScalarAsync(CancellationToken.None).GetAwaiter().GetResult();

    public override async Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
    {
        HranaExecuteResult result = await ExecutePipelineAsync(cancellationToken).ConfigureAwait(false);
        if (result.Rows.Count == 0 || result.Rows[0].Count == 0)
        {
            return null;
        }

        return DecodeValue(result.Rows[0][0]);
    }

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
        ExecuteDbDataReaderAsync(behavior, CancellationToken.None).GetAwaiter().GetResult();

    protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
    {
        HranaExecuteResult result = await ExecutePipelineAsync(cancellationToken).ConfigureAwait(false);
        return new HranaDataReader(result);
    }

    private async Task<HranaExecuteResult> ExecutePipelineAsync(CancellationToken cancellationToken)
    {
        using CancellationTokenSource? linkedCts = cancellationToken.CanBeCanceled && connectionCancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, connectionCancellationToken)
            : null;
        CancellationToken effectiveCt = linkedCts?.Token
            ?? (cancellationToken.CanBeCanceled ? cancellationToken : connectionCancellationToken);

        List<HranaNamedArg>? namedArgs = _parameters.Count > 0 ? new List<HranaNamedArg>(_parameters.Count) : null;
        for (int i = 0; i < _parameters.Count; i++)
        {
            HranaDbParameter param = _parameters[i];
            string name = param.ParameterName.TrimStart('@', ':', '$');
            namedArgs!.Add(new HranaNamedArg(name, EncodeValue(param.Value)));
        }

        HranaPipelineRequest payload = new(
        [
            new HranaRequestItem("execute", new HranaStmt(CommandText, namedArgs)),
            new HranaRequestItem("close", null),
        ]);

        string json = JsonSerializer.Serialize(payload, HranaJsonContext.Default.HranaPipelineRequest);
        using HttpRequestMessage request = new(HttpMethod.Post, pipelineUri)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        if (authToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authToken);
        }

        using HttpResponseMessage response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveCt).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content.ReadAsStreamAsync(effectiveCt).ConfigureAwait(false);
        HranaPipelineResponse? parsed = await JsonSerializer.DeserializeAsync(
            stream,
            HranaJsonContext.Default.HranaPipelineResponse,
            effectiveCt).ConfigureAwait(false);

        if (parsed is null || parsed.Results.Count == 0)
        {
            throw new InvalidOperationException("Empty response from libSQL Hrana pipeline.");
        }

        HranaResultItem first = parsed.Results[0];
        if (!string.Equals(first.Type, "ok", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"libSQL error: {first.Error?.Message ?? "unknown error"}");
        }

        return first.Response?.Result
            ?? throw new InvalidOperationException("Missing execute result in libSQL Hrana response.");
    }

    private static HranaValue EncodeValue(object? value) => value switch
    {
        null or DBNull => new HranaValue("null", null, null),
        string s => new HranaValue("text", JsonSerializer.SerializeToElement(s, HranaJsonContext.Default.String), null),
        bool b => new HranaValue("integer", JsonSerializer.SerializeToElement(b ? "1" : "0", HranaJsonContext.Default.String), null),
        int i => new HranaValue("integer", JsonSerializer.SerializeToElement(i.ToString(CultureInfo.InvariantCulture), HranaJsonContext.Default.String), null),
        long l => new HranaValue("integer", JsonSerializer.SerializeToElement(l.ToString(CultureInfo.InvariantCulture), HranaJsonContext.Default.String), null),
        double d => new HranaValue("float", JsonSerializer.SerializeToElement(d, HranaJsonContext.Default.Double), null),
        float f => new HranaValue("float", JsonSerializer.SerializeToElement((double)f, HranaJsonContext.Default.Double), null),
        byte[] bytes => new HranaValue("blob", null, Convert.ToBase64String(bytes)),
        _ => new HranaValue("text", JsonSerializer.SerializeToElement(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty, HranaJsonContext.Default.String), null),
    };

    internal static object DecodeValue(HranaValue cell) => cell.Type switch
    {
        "null" => DBNull.Value,
        "text" => cell.Value?.GetString() ?? string.Empty,
        "integer" => cell.Value is { ValueKind: JsonValueKind.Number } num
            ? num.GetInt64()
            : long.Parse(cell.Value?.GetString() ?? "0", CultureInfo.InvariantCulture),
        "float" => cell.Value is { ValueKind: JsonValueKind.Number } flt
            ? flt.GetDouble()
            : double.Parse(cell.Value?.GetString() ?? "0", CultureInfo.InvariantCulture),
        "blob" => cell.Base64 is not null ? Convert.FromBase64String(cell.Base64) : Array.Empty<byte>(),
        _ => DBNull.Value,
    };
}

internal sealed class HranaDbParameter : DbParameter
{
    public override DbType DbType { get; set; }
    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
    public override bool IsNullable { get; set; } = true;
    [AllowNull]
    public override string ParameterName { get; set; } = string.Empty;
    public override int Size { get; set; }
    [AllowNull]
    public override string SourceColumn { get; set; } = string.Empty;
    public override bool SourceColumnNullMapping { get; set; }
    public override object? Value { get; set; }
    public override void ResetDbType() => DbType = DbType.Object;
}

internal sealed class HranaParameterCollection : DbParameterCollection
{
    private readonly List<HranaDbParameter> _items = [];

    public new HranaDbParameter this[int index] => _items[index];
    public override int Count => _items.Count;
    public override object SyncRoot => _items;

    public override int Add(object value)
    {
        _items.Add((HranaDbParameter)value);
        return _items.Count - 1;
    }

    public override void AddRange(Array values)
    {
        foreach (object value in values)
        {
            _items.Add((HranaDbParameter)value);
        }
    }

    public override void Clear() => _items.Clear();
    public override bool Contains(object value) => _items.Contains((HranaDbParameter)value);
    public override bool Contains(string value) => IndexOf(value) >= 0;
    public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    public override IEnumerator GetEnumerator() => _items.GetEnumerator();
    public override int IndexOf(object value) => _items.IndexOf((HranaDbParameter)value);
    public override int IndexOf(string parameterName) => _items.FindIndex(p => string.Equals(p.ParameterName, parameterName, StringComparison.OrdinalIgnoreCase));
    public override void Insert(int index, object value) => _items.Insert(index, (HranaDbParameter)value);
    public override void Remove(object value) => _items.Remove((HranaDbParameter)value);
    public override void RemoveAt(int index) => _items.RemoveAt(index);
    public override void RemoveAt(string parameterName)
    {
        int idx = IndexOf(parameterName);
        if (idx >= 0)
        {
            _items.RemoveAt(idx);
        }
    }

    protected override DbParameter GetParameter(int index) => _items[index];
    protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];
    protected override void SetParameter(int index, DbParameter value) => _items[index] = (HranaDbParameter)value;
    protected override void SetParameter(string parameterName, DbParameter value) => _items[IndexOf(parameterName)] = (HranaDbParameter)value;
}

internal sealed class HranaDataReader(HranaExecuteResult result) : DbDataReader
{
    private int _rowIndex = -1;
    private bool _closed;

    public override int FieldCount => result.Cols.Count;
    public override int RecordsAffected => (int)result.AffectedRowCount;
    public override bool HasRows => result.Rows.Count > 0;
    public override bool IsClosed => _closed;
    public override int Depth => 0;

    public override object this[int ordinal] => GetValue(ordinal);
    public override object this[string name] => GetValue(GetOrdinal(name));

    public override bool Read()
    {
        if (_closed || _rowIndex + 1 >= result.Rows.Count)
        {
            return false;
        }

        _rowIndex++;
        return true;
    }

    public override bool NextResult() => false;
    public override void Close() => _closed = true;

    public override string GetName(int ordinal) => result.Cols[ordinal].Name ?? string.Empty;

    public override int GetOrdinal(string name)
    {
        for (int i = 0; i < result.Cols.Count; i++)
        {
            if (string.Equals(result.Cols[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public override string GetDataTypeName(int ordinal) => result.Cols[ordinal].Decltype ?? "TEXT";

    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)]
    public override Type GetFieldType(int ordinal)
    {
        if (_rowIndex >= 0 && _rowIndex < result.Rows.Count)
        {
            return result.Rows[_rowIndex][ordinal].Type switch
            {
                "integer" => typeof(long),
                "float" => typeof(double),
                "blob" => typeof(byte[]),
                _ => typeof(string),
            };
        }

        string decl = (result.Cols[ordinal].Decltype ?? string.Empty).ToUpperInvariant();
        if (decl.Contains("INT", StringComparison.Ordinal))
        {
            return typeof(long);
        }

        if (decl.Contains("REAL", StringComparison.Ordinal) || decl.Contains("FLOA", StringComparison.Ordinal) || decl.Contains("DOUB", StringComparison.Ordinal))
        {
            return typeof(double);
        }

        if (decl.Contains("BLOB", StringComparison.Ordinal))
        {
            return typeof(byte[]);
        }

        return typeof(string);
    }

    public override bool IsDBNull(int ordinal) => result.Rows[_rowIndex][ordinal].Type == "null";
    public override object GetValue(int ordinal) => HranaDbCommand.DecodeValue(result.Rows[_rowIndex][ordinal]);

    public override int GetValues(object[] values)
    {
        int count = Math.Min(values.Length, FieldCount);
        for (int i = 0; i < count; i++)
        {
            values[i] = GetValue(i);
        }

        return count;
    }

    public override bool GetBoolean(int ordinal) => GetInt64(ordinal) != 0;
    public override byte GetByte(int ordinal) => checked((byte)GetInt64(ordinal));
    public override short GetInt16(int ordinal) => checked((short)GetInt64(ordinal));
    public override int GetInt32(int ordinal) => checked((int)GetInt64(ordinal));
    public override long GetInt64(int ordinal) => Convert.ToInt64(GetValue(ordinal), CultureInfo.InvariantCulture);
    public override float GetFloat(int ordinal) => Convert.ToSingle(GetValue(ordinal), CultureInfo.InvariantCulture);
    public override double GetDouble(int ordinal) => Convert.ToDouble(GetValue(ordinal), CultureInfo.InvariantCulture);
    public override decimal GetDecimal(int ordinal) => Convert.ToDecimal(GetValue(ordinal), CultureInfo.InvariantCulture);
    public override string GetString(int ordinal) => (string)GetValue(ordinal);
    public override char GetChar(int ordinal) => GetString(ordinal)[0];
    public override Guid GetGuid(int ordinal) => Guid.Parse(GetString(ordinal));
    public override DateTime GetDateTime(int ordinal) => DateTime.Parse(GetString(ordinal), CultureInfo.InvariantCulture);
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
    public override IEnumerator GetEnumerator() => new DbEnumerator(this);
}

internal sealed record HranaPipelineRequest(
    [property: JsonPropertyName("requests")] IReadOnlyList<HranaRequestItem> Requests);

internal sealed record HranaRequestItem(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("stmt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HranaStmt? Stmt);

internal sealed record HranaStmt(
    [property: JsonPropertyName("sql")] string Sql,
    [property: JsonPropertyName("named_args"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<HranaNamedArg>? NamedArgs);

internal sealed record HranaNamedArg(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("value")] HranaValue Value);

internal sealed record HranaValue(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("value"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Value,
    [property: JsonPropertyName("base64"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Base64);

internal sealed record HranaPipelineResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<HranaResultItem> Results);

internal sealed record HranaResultItem(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("response")] HranaResponseBody? Response,
    [property: JsonPropertyName("error")] HranaError? Error);

internal sealed record HranaResponseBody(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("result")] HranaExecuteResult? Result);

internal sealed record HranaExecuteResult(
    [property: JsonPropertyName("cols")] IReadOnlyList<HranaColumn> Cols,
    [property: JsonPropertyName("rows")] IReadOnlyList<IReadOnlyList<HranaValue>> Rows,
    [property: JsonPropertyName("affected_row_count")] long AffectedRowCount);

internal sealed record HranaColumn(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("decltype")] string? Decltype);

internal sealed record HranaError(
    [property: JsonPropertyName("message")] string? Message);

[JsonSerializable(typeof(HranaPipelineRequest))]
[JsonSerializable(typeof(HranaPipelineResponse))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(double))]
internal sealed partial class HranaJsonContext : JsonSerializerContext;
