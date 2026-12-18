using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IslamiApi.Haqq.Controllers;

[ApiController]
[Produces("application/json")]
[Authorize(Roles = "customer")]
public abstract class LearnerController : ControllerBase
{
    protected int UserId => int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")!.Value);
    protected IActionResult Error(int status, string code) => StatusCode(status, new IslamiApi.DTOs.ErrorResponse(code));
}
