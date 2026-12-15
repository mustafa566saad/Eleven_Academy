-- Run once after the migration on installations with startup seeding disabled.
-- Grant only newly inserted permissions to existing built-in administrators.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @new TABLE (Id uniqueidentifier);
INSERT INTO dbo.Permissions (Id, Code, Module, Description)
OUTPUT inserted.Id INTO @new
SELECT NEWID(), p.Code, LEFT(p.Code, CHARINDEX('.', p.Code) - 1), p.Code
FROM (VALUES ('admissions.read'), ('admissions.approve'), ('admissions.reject'), ('admissions.waitlist'),
    ('admissions.cancel'), ('admissions.reports'), ('pricing.reports')) p(Code)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions WITH (UPDLOCK, HOLDLOCK) WHERE Code = p.Code);

INSERT INTO dbo.RolePermissions (RoleId, PermissionId)
SELECT r.Id, p.Id FROM dbo.Roles r CROSS JOIN @new p
WHERE r.Name IN ('Admin', 'SuperAdmin') AND r.IsSystem = 1;
COMMIT;
