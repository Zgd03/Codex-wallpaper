namespace CodexWallpaper.Models;

internal sealed record RecoveryEntry
{
    public long Hwnd { get; init; }
    public int ProcessId { get; init; }
    public long OriginalExStyle { get; init; }
    public bool HadLayeredStyle { get; init; }
    public uint OriginalColorKey { get; init; }
    public byte OriginalAlpha { get; init; } = 255;
    public uint OriginalFlags { get; init; }
}

internal sealed record RecoveryDocument
{
    public int Version { get; init; } = 1;
    public List<RecoveryEntry> Entries { get; init; } = [];
}

