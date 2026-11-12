using System.Security.Claims;
using Byui.Schedule.Core.Common;
using Byui.Extensions.Configuration.AzureAuthentication.Common;
using Microsoft.AspNetCore.Http;

namespace Byui.Schedule.Api.Common
{
    public class ApiCurrentUserService : ICurrentUserService
    {
        public string Inumber { get; }
        public string Name { get; }
        public ApiCurrentUserService(IHttpContextAccessor httpContextAccessor)
        {
            ClaimsPrincipal user = httpContextAccessor.HttpContext?.User;
            if (user == null)
            {
                return;
            }

            // set our I-Number and Name appropriately based on whether a person called us or an application
            // look for the I-Number first because the AppId will be present in an Access Token of a developer for the API
            string inumber = user.Inumber();
            if (!string.IsNullOrWhiteSpace(inumber))
            {
                Name = user.FindFirstValue(ByuiClaimTypes.SurnameCommaPreferredName);
                Inumber = inumber;
            }
            else
            {
                Name = user.ApplicationClientId();
                Inumber = null;
            }
        }
    }
}