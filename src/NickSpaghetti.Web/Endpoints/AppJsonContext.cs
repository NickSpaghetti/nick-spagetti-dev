using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Endpoints;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(IReadOnlyList<PostDto>))]
[JsonSerializable(typeof(IReadOnlyList<ProjectDto>))]
[JsonSerializable(typeof(PostDto))]
[JsonSerializable(typeof(ProjectDto))]
[JsonSerializable(typeof(CreatePostRequest))]
[JsonSerializable(typeof(CreateProjectRequest))]
[JsonSerializable(typeof(DeletedResult))]
[JsonSerializable(typeof(UploadedMedia))]
[JsonSerializable(typeof(AdminEditLinkDto))]
[JsonSerializable(typeof(ClientErrorReport))]
[JsonSerializable(typeof(ProblemDetails))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
