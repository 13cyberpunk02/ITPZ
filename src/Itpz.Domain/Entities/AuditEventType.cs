namespace Itpz.Domain.Entities;

public enum AuditEventType
{
    Login = 1,
    Logout = 2,
    UserCreated = 3,
    UserChanged = 4,
    UserStatusChanged = 5,
    ProjectCreated = 6,
    ProjectChanged = 7,
    ProjectDeleted = 8,
    NoteChanged = 9,
    FileUploaded = 10,
    FileChanged = 11,
    FileDeleted = 12,
    LoginFailed = 13,
    FormatChanged = 14,
    Downloaded = 15,
    CheckRun = 16,
}
