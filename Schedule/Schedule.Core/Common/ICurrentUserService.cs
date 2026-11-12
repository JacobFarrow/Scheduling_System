namespace Byui.Schedule.Core.Common
{
    /// <summary>
    /// Provides us access to the current user of the system/code.
    /// </summary>
    public interface ICurrentUserService
    {
        string Inumber { get; }
        string Name { get; }
    }
}
