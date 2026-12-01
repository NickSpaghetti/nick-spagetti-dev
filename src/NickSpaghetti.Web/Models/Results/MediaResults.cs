using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Models.Results;

public union MediaUploadResult(UploadedMedia, MediaValidationException, MediaDependencyException);
