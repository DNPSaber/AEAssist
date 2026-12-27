namespace AEAssist4.Config;

/// <summary>Visibility preferences shared by all jobs, independent of saved layouts.</summary>
[Serializable]
public sealed class OverlayVisibilitySettings
{
    public OverlayVisibilityMode Controls { get; set; }
    public OverlayVisibilityMode Hotkeys { get; set; }
    public OverlayVisibilityMode Capsule { get; set; }
    public OverlayVisibilityMode TankSupportBar { get; set; }
    /// <summary>Hide all overlays while in quest dialogue or a cutscene.</summary>
    public bool HideDuringQuestEvent { get; set; } = true;

    internal void Normalize()
    {
        Controls = Controls.Normalize();
        Hotkeys = Hotkeys.Normalize();
        Capsule = Capsule.Normalize();
        TankSupportBar = TankSupportBar.Normalize();
    }
}
