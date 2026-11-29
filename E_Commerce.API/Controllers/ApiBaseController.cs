using Asp.Versioning;
using E_Commerce.Application.Common;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Security.Claims;

namespace E_Commerce.API.Controllers
{
    [ApiVersion("1.0")]
    [Route("api/v{version:apiVersion}/[controller]")]
    [ApiController]
    public class ApiBaseController : ControllerBase
    {
        public static ActionResult<T> ToActionResult<T>(Result<T> result)
        {
            //Success
            if (result.IsSuccess)
            {
                return new OkObjectResult(result.data);
            }
            else
            {
                return ToProblem(result.Errors);
            }
        }

        public static ActionResult ToActionResult(Result result)
        {

            if (result.IsSuccess)
            {
                return new OkResult();
            }
            else
            {
                return ToProblem(result.Errors);
            }
        }

        //Fail
        protected static ObjectResult ToProblem(IReadOnlyList<Error> errors)
        {
            var errorList = errors is { Count: > 0 }
                ? errors
                : new[] { Error.Failure("General.Failure", "An unexpected error occurred.") };

            var firstError = errorList[0];

            var statusCode = firstError.ErrorType switch
            {
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Validation => StatusCodes.Status400BadRequest,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
                ErrorType.InValidCreadntials => StatusCodes.Status401Unauthorized,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                _ => StatusCodes.Status500InternalServerError
            };

            var problem = new ProblemDetails()
            {
                Status = statusCode,
                Title = firstError.Code,
                Detail = firstError.Description,
                Extensions = { ["errors"] = errorList }
            };

            return new ObjectResult(problem) { StatusCode = statusCode };

        }

        protected string GetEmailFromToken()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? throw new UnauthorizedAccessException("Email claim not found");
            return email;
        }

        // The authenticated user's id (from the NameIdentifier claim issued by TokenService). Baskets are
        // owned and keyed by this id, so helper is what enforces basket ownership across endpoints.
        protected string GetBasketOwnerId()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException("User id claim not found");
            return userId;
        }

    }
}
