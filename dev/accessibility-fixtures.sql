-- Test-only identity. Apply only to a fresh disposable accessibility sandbox.
INSERT INTO Users (IamId, Name, Email, Kerberos, IsAdmin, IsActive, CreatedAt, UpdatedAt)
VALUES ('a11y-admin', 'Accessibility Admin', 'a11y-admin@example.test', 'a11y-admin',
        1, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
