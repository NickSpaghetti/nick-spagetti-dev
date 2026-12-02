namespace NickSpaghetti.Web.Models;

public sealed record ImportFieldDiff(string Field, string ExistingValue, string IncomingValue);
