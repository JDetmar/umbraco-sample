using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Umbraco.Cms.Api.Management.Controllers.TemporaryFile;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models.TemporaryFile;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using UmbracoSample.Domain.Media;

namespace UmbracoSample.Hosting.Media;

/// <summary>
/// Umbraco's temporary files, which every back-office upload passes through before a media item can use it, with
/// <see cref="VideoUploadCheck"/> in front. A refused video is never written, so nothing of it can reach the media store,
/// whichever media type or property it was meant for. A property validator would be too late: Umbraco 17 stores the file
/// while it validates the item (research R1).
/// </summary>
public sealed class CheckedTemporaryFileService(ITemporaryFileService inner, VideoUploadCheck check, IHttpContextAccessor http)
    : ITemporaryFileService
{
    public async Task<Attempt<TemporaryFileModel?, TemporaryFileOperationStatus>> CreateAsync(CreateTemporaryFileModel createModel)
    {
        ArgumentNullException.ThrowIfNull(createModel);

        var request = http.HttpContext;
        if (check.AppliesTo(createModel.FileName)
            && await check.RefusalAsync(createModel.Key, createModel.OpenReadStream, request?.RequestAborted ?? CancellationToken.None) is { } reason)
        {
            request?.Items[typeof(VideoRefusalReason)] = reason;
            return Attempt.FailWithStatus<TemporaryFileModel?, TemporaryFileOperationStatus>(TemporaryFileOperationStatus.UploadBlocked, null);
        }

        return await inner.CreateAsync(createModel);
    }

    public Task<Attempt<TemporaryFileModel?, TemporaryFileOperationStatus>> DeleteAsync(Guid key) => inner.DeleteAsync(key);

    public Task<TemporaryFileModel?> GetAsync(Guid key) => inner.GetAsync(key);

    public Task<IEnumerable<Guid>> CleanUpOldTempFiles() => inner.CleanUpOldTempFiles();
}

/// <summary>
/// Tells the editor which limit a refused video broke. Umbraco answers any blocked upload with one general title; the back
/// office shows the title it gets, so this gives it the message for the reason.
/// </summary>
public sealed class VideoRefusalFilter : IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Controller is CreateTemporaryFileController
            && context.HttpContext.Items.TryGetValue(typeof(VideoRefusalReason), out var refusal)
            && refusal is VideoRefusalReason reason)
        {
            context.Result = new BadRequestObjectResult(new ProblemDetails
            {
                Type = "Error",
                Title = VideoUploadMessages.For(reason),
                Status = StatusCodes.Status400BadRequest,
                Extensions = { ["operationStatus"] = nameof(TemporaryFileOperationStatus.UploadBlocked) },
            });
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
