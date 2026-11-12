namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

/// <summary>
/// What the resume marker label of a server says about a plan change that has begun. A change powers the server off
/// before it moves it, so the marker is what lets a retry finish the job and leave the server as it was. The values
/// start at 1.
/// </summary>
public enum HetznerPlanChangeMark
{
    /// <summary>The server carries no marker: no plan change is under way.</summary>
    None = 1,

    /// <summary>
    /// A plan change is under way and the server was running before it, so it is to run again at the end.
    /// </summary>
    WasRunning = 2,

    /// <summary>A plan change is under way and the server was off before it, so it stays off at the end.</summary>
    WasOff = 3,
}
