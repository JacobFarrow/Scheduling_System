namespace Byui.Schedule.Core.Common
{
    /// <summary>
    /// Simple success/failure answer from a service, with a friendly error message to show on screen.
    /// </summary>
    public class Result
    {
        public bool Success { get; private init; }
        public string Error { get; private init; }

        public static Result Ok() => new() { Success = true };
        public static Result Fail(string error) => new() { Success = false, Error = error };
    }
}
