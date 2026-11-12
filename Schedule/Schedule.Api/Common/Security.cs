namespace Byui.Schedule.Api.Common
{
    public static class Security
    {
        /// <summary>
        /// These constants must match the roles that your Azure App Registration is configured to release.
        /// </summary>
        public static class ApplicationRoles
        {
            // TODO replace with your application role with the one in Azure, you should create a role for software engineers in Azure that match this one
            public const string ExampleFunction = "Applications.ExampleFunction";
            public const string SoftwareEngineer = "Users.SoftwareEngineer";
        }

        /// <summary>
        /// Contains the policy names that are used in the Web API.
        /// </summary>
        /// <remarks>
        /// NOTE: If you apply more than one policy on an endpoint, then ALL policies must be satisfied.
        /// </remarks>
        public static class Policies
        {
            // TODO Rename this to something meaningful, for example "ReadAccess" and "WriteAccess".
            // TODO It can also be more granular, "ReadHoldAccess" or "WriteHoldAccess" or for a Third party: "PathwayIcsAccess"
            public const string ExampleFunctionAccess = "ExampleFunctionAccess";
        }
    }
}
