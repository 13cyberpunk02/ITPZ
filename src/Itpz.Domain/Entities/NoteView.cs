namespace Itpz.Domain.Entities;

/// <summary>Как пользователь работает с запиской.</summary>
public enum NoteView
{
    /// <summary>Вся записка одной страницей, вложенные разделы раскрываются на месте.</summary>
    Document,

    /// <summary>Разделы верхнего уровня - шаги мастера.</summary>
    Steps,

    /// <summary>По одному разделу: вложенные открываются переходом.</summary>
    Sections,
}
