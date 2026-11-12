using Byui.Schedule.Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Byui.Schedule.Api.Controllers
{
    [Route("examples")]
    [Authorize(Policy = Security.Policies.ExampleFunctionAccess)]
    [ApiController]
    public class ExampleController : ControllerBase
    {
        [HttpGet]
        public ActionResult<string[]> GetValues()
        {
            return Ok(new[] { "Value 1", "Value 2" });
        }
    }
}