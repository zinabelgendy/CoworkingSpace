
using Microsoft.AspNetCore.Mvc;

namespace CoWorkingSpace.Api.Common;
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult Handle(Result r) => r.Succeeded ? NoContent() : Fail(r);

    protected IActionResult Handle<T>(Result<T> r) => r.Succeeded ? Ok(r.Value) : Fail(r);

    IActionResult Fail(Result r) => r.Kind switch
    {
        ErrorKind.NotFound => NotFound(r.Error),
        ErrorKind.Conflict => Conflict(r.Error),
        _ => BadRequest(r.Error)
    };
}