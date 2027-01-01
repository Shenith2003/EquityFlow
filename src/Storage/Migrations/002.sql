-- Changes in the same atomic operation share Batch. Keep full before/after records.
CREATE TABLE AuditLog (
    Revision INTEGER PRIMARY KEY AUTOINCREMENT,
    Batch TEXT NOT NULL,
    Date TEXT NOT NULL,
    Action TEXT NOT NULL,
    Type TEXT NOT NULL,
    Id TEXT NOT NULL,
    Before TEXT NOT NULL,
    After TEXT NOT NULL
) STRICT;
CREATE INDEX ChangeHistory ON AuditLog(Type,Id,Revision);
CREATE INDEX RelatedChanges ON AuditLog(Batch);
CREATE TRIGGER KeepAuditRows BEFORE DELETE ON AuditLog
BEGIN SELECT RAISE(ABORT,'Audit records are permanent'); END;
CREATE TRIGGER KeepAuditHistory BEFORE UPDATE ON AuditLog
BEGIN SELECT RAISE(ABORT,'Audit records are permanent'); END;
CREATE TABLE BackupHistory (
    Sequence INTEGER PRIMARY KEY AUTOINCREMENT,
    Date TEXT NOT NULL,
    Path TEXT NOT NULL,
    Action TEXT NOT NULL
) STRICT;
