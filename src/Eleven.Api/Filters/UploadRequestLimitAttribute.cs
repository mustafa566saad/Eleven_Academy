using Eleven.Application.Common.Options;
using Eleven.Application.Common.Uploads;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace Eleven.Api.Filters;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class UploadRequestLimitAttribute(UploadCategory category) : Attribute, IResourceFilter, IOrderedFilter
{
    public const long OverheadBytes = 1024L * 1024L;

    public UploadCategory Category { get; } = category;

    public int Order => -1000;

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var options = context.HttpContext.RequestServices
            .GetRequiredService<IOptions<UploadPolicyOptions>>()
            .Value;

        var policy = options.GetPolicy(Category);
        var maxFiles = Math.Max(1, policy.MaxFiles);
        var maxBodySize = checked(policy.MaxBytes * maxFiles + OverheadBytes);

        var bodySizeFeature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (bodySizeFeature is not null && !bodySizeFeature.IsReadOnly)
        {
            bodySizeFeature.MaxRequestBodySize = maxBodySize;
        }

        context.HttpContext.Features.Set<IFormFeature>(new FormFeature(
            context.HttpContext.Request,
            new FormOptions
            {
                MultipartBodyLengthLimit = maxBodySize,
                ValueLengthLimit = int.MaxValue,
                MultipartHeadersLengthLimit = int.MaxValue
            }));
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
