using Asp.Versioning;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public abstract class BaseApiController : ControllerBase
{
    private static readonly System.Resources.ResourceManager AuthMessages =
        new("Eleven.Api.Resources.Auth", typeof(BaseApiController).Assembly);

    protected IActionResult HandleResult<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return result.Value is null ? NoContent() : Ok(result.Value);
        }

        return HandleFailure(result.Error);
    }

    protected IActionResult HandleResult(Result result)
    {
        if (result.IsSuccess)
        {
            return NoContent();
        }

        return HandleFailure(result.Error);
    }

    private ObjectResult HandleFailure(Error error)
    {
        var statusCode = error.Type switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status400BadRequest
        };

        if (error.Code is "Auth.EmailAlreadyExists" or "Auth.EmailNotConfirmed" or "Auth.MailUnavailable")
        {
            if (error.Code == "Auth.MailUnavailable") statusCode = StatusCodes.Status503ServiceUnavailable;
            var language = HttpContext.RequestServices.GetRequiredService<Eleven.Application.Common.Interfaces.ILanguageContext>();
            var culture = System.Globalization.CultureInfo.GetCultureInfo(language.Language == "ar" ? "ar" : "en");
            return Problem(statusCode: statusCode, title: error.Code, detail: AuthMessages.GetString(error.Code, culture));
        }

        if (error.Description.Length == 0 || error.Code.StartsWith("Coupon.") || error.Code.StartsWith("Admission.") ||
            error.Code is "Discount.Invalid" or "Discount.Target" or "Discount.Audience" or "Enrollment.CouponRejected" ||
            error.Description is "cohortId" or "planId")
        {
            var language = HttpContext.RequestServices.GetRequiredService<Eleven.Application.Common.Interfaces.ILanguageContext>();
            var code = error.Code == "Enrollment.CouponRejected" ? error.Description : error.Code;
            var detail = Eleven.Application.Admissions.AdmissionText.Get(code, language.Language);
            if (statusCode == 400)
            {
                var field = code.StartsWith("Coupon.") ? "couponCodes" : error.Description;
                return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [detail] })
                    { Title = code, Detail = detail, Status = statusCode });
            }
            return Problem(statusCode: statusCode, title: code, detail: detail);
        }

        return Problem(
            statusCode: statusCode,
            title: error.Code,
            detail: error.Description,
            type: $"https://httpstatuses.com/{statusCode}");
    }
}
