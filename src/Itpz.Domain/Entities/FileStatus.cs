namespace Itpz.Domain.Entities;

public enum FileStatus
{
    /// <summary>Загружается по частям.</summary>
    Uploading = 1,

    /// <summary>Загружен, но не привязан к записке.</summary>
    Unlinked = 2,

    /// <summary>Привязан к разделу записки.</summary>
    Linked = 3,
}
