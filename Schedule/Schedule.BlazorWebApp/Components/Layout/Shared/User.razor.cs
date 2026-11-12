using Byui.Schedule.Core.Common;
using Byui.Schedule.BlazorWebApp.Models;
using Microsoft.AspNetCore.Components;


namespace Byui.Schedule.BlazorWebApp.Components.Layout.Shared
{
    public partial class User
    {
        public UserModel UserModel { get; set; } = new UserModel { Name = "Guest" };
        
        [Inject]
        protected ICurrentUserService? CurrentUserService { get; set; }

        [Inject]
        protected ILogger<User> Logger { get; set; } = null!;

        protected override async Task OnInitializedAsync()
        {
            Logger.LogInformation("User.OnInitializedAsync - Initializing user component");
            await DetermineUserName();
        }

        /// <summary>
        /// Determines the user name from the CurrentUserService
        /// </summary>
        /// <returns>Task representing the async operation</returns>
        private Task DetermineUserName()
        {
            if (!string.IsNullOrWhiteSpace(CurrentUserService?.Name))
            {
                UserModel = new UserModel { Name = CurrentUserService.Name };
                Logger.LogInformation("User component - Using CurrentUserService name: {userModelName}", UserModel.Name);
            }
            else
            {
                UserModel = new UserModel { Name = "Sign In" };
                Logger.LogInformation("User component - No authenticated user found, showing sign in");
            }
            
            return Task.CompletedTask;
        }
    }
}
