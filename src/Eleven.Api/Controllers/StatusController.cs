using Asp.Versioning;
using Eleven.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[ApiVersion("1.0")]
public class StatusController : BaseApiController
{
    private readonly IDateTimeProvider _dateTimeProvider;

    public StatusController(IDateTimeProvider dateTimeProvider)
    {
        _dateTimeProvider = dateTimeProvider;
    }

    [HttpGet]
    public IActionResult GetStatus()
    {
        return Ok(new
        {
            Service = "Eleven Academy API",
            Version = "v1",
            Timestamp = _dateTimeProvider.UtcNow,
            Status = "Operational"
        });
    }
}

