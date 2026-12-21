using Microsoft.EntityFrameworkCore;

namespace UARMS.Infrastructure.Persistence;

// Additive development upgrade for pre-academic databases created by EnsureCreated.
// Never drop or recreate existing identity data. Production migrations remain a release gate.
public static class AcademicSchemaUpgrade
{
    public static async Task ApplyAsync(AppDbContext db)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (db.Database.IsSqlite())
        {
            foreach (var statement in Sqlite)
                await db.Database.ExecuteSqlRawAsync(statement);
        }
        else if (db.Database.IsSqlServer())
        {
            foreach (var statement in SqlServer)
                await db.Database.ExecuteSqlRawAsync(statement);
        }
        else throw new InvalidOperationException("Unsupported academic database provider.");
        await tx.CommitAsync();
    }

    private static readonly string[] Sqlite =
    [
        """CREATE TABLE IF NOT EXISTS UniversityBranches (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, NormalizedName TEXT NOT NULL)""",
        """CREATE UNIQUE INDEX IF NOT EXISTS IX_UniversityBranches_NormalizedName ON UniversityBranches(NormalizedName)""",
        """CREATE TABLE IF NOT EXISTS Departments (Id TEXT NOT NULL PRIMARY KEY, BranchId TEXT NOT NULL REFERENCES UniversityBranches(Id) ON DELETE RESTRICT, Name TEXT NOT NULL, NormalizedName TEXT NOT NULL, UNIQUE(BranchId,Id))""",
        """CREATE UNIQUE INDEX IF NOT EXISTS IX_Departments_BranchId_NormalizedName ON Departments(BranchId,NormalizedName)""",
        """CREATE TABLE IF NOT EXISTS BranchAssignments (UserId TEXT NOT NULL PRIMARY KEY REFERENCES AspNetUsers(Id) ON DELETE CASCADE, BranchId TEXT NOT NULL REFERENCES UniversityBranches(Id) ON DELETE RESTRICT)""",
        """CREATE INDEX IF NOT EXISTS IX_BranchAssignments_BranchId ON BranchAssignments(BranchId)""",
        """CREATE TABLE IF NOT EXISTS Students (Id TEXT NOT NULL PRIMARY KEY, BranchId TEXT NOT NULL, DepartmentId TEXT NOT NULL, FullName TEXT NOT NULL, NormalizedName TEXT NOT NULL, StudentCode TEXT NULL, IdentityKey TEXT NOT NULL, FOREIGN KEY(BranchId,DepartmentId) REFERENCES Departments(BranchId,Id) ON DELETE RESTRICT)""",
        """CREATE UNIQUE INDEX IF NOT EXISTS IX_Students_BranchId_IdentityKey ON Students(BranchId,IdentityKey)""",
        """CREATE INDEX IF NOT EXISTS IX_Students_BranchId_NormalizedName ON Students(BranchId,NormalizedName)""",
        """CREATE INDEX IF NOT EXISTS IX_Students_BranchId_DepartmentId ON Students(BranchId,DepartmentId)""",
        """CREATE TABLE IF NOT EXISTS RosterImports (Id TEXT NOT NULL PRIMARY KEY, BranchId TEXT NOT NULL, DepartmentId TEXT NOT NULL, FileHash TEXT NOT NULL, ActorId TEXT NOT NULL, Count INTEGER NOT NULL, OccurredUtc TEXT NOT NULL, FOREIGN KEY(BranchId,DepartmentId) REFERENCES Departments(BranchId,Id) ON DELETE RESTRICT)""",
        """CREATE UNIQUE INDEX IF NOT EXISTS IX_RosterImports_BranchId_FileHash ON RosterImports(BranchId,FileHash)""",
        """CREATE INDEX IF NOT EXISTS IX_RosterImports_BranchId_DepartmentId ON RosterImports(BranchId,DepartmentId)""",
        """CREATE TABLE IF NOT EXISTS AnnualStudentRecords (Id TEXT NOT NULL PRIMARY KEY, StudentId TEXT NOT NULL REFERENCES Students(Id) ON DELETE RESTRICT, ContextHash TEXT NOT NULL, SourceHash TEXT NOT NULL, AcademicYear TEXT NULL, Stage TEXT NULL, StudyType TEXT NULL, Cohort TEXT NULL, SourceFile TEXT NOT NULL, Sheet TEXT NOT NULL, StudentRow INTEGER NOT NULL, IncompleteAttempts INTEGER NOT NULL, GradesJson TEXT NOT NULL, ActorId TEXT NOT NULL, OccurredUtc TEXT NOT NULL)""",
        """CREATE UNIQUE INDEX IF NOT EXISTS IX_AnnualStudentRecords_StudentId_ContextHash ON AnnualStudentRecords(StudentId,ContextHash)""",
        """CREATE UNIQUE INDEX IF NOT EXISTS IX_AnnualStudentRecords_StudentId_SourceHash ON AnnualStudentRecords(StudentId,SourceHash)"""
    ];

    private static readonly string[] SqlServer =
    [
        """IF OBJECT_ID(N'UniversityBranches',N'U') IS NULL BEGIN CREATE TABLE UniversityBranches (Id uniqueidentifier NOT NULL PRIMARY KEY,Name nvarchar(120) NOT NULL,NormalizedName nvarchar(160) NOT NULL); CREATE UNIQUE INDEX IX_UniversityBranches_NormalizedName ON UniversityBranches(NormalizedName); END""",
        """IF OBJECT_ID(N'Departments',N'U') IS NULL BEGIN CREATE TABLE Departments (Id uniqueidentifier NOT NULL PRIMARY KEY,BranchId uniqueidentifier NOT NULL REFERENCES UniversityBranches(Id),Name nvarchar(120) NOT NULL,NormalizedName nvarchar(160) NOT NULL,UNIQUE(BranchId,Id)); CREATE UNIQUE INDEX IX_Departments_BranchId_NormalizedName ON Departments(BranchId,NormalizedName); END""",
        """IF OBJECT_ID(N'BranchAssignments',N'U') IS NULL BEGIN CREATE TABLE BranchAssignments (UserId nvarchar(450) NOT NULL PRIMARY KEY REFERENCES AspNetUsers(Id) ON DELETE CASCADE,BranchId uniqueidentifier NOT NULL REFERENCES UniversityBranches(Id)); CREATE INDEX IX_BranchAssignments_BranchId ON BranchAssignments(BranchId); END""",
        """IF OBJECT_ID(N'Students',N'U') IS NULL BEGIN CREATE TABLE Students (Id uniqueidentifier NOT NULL PRIMARY KEY,BranchId uniqueidentifier NOT NULL,DepartmentId uniqueidentifier NOT NULL,FullName nvarchar(160) NOT NULL,NormalizedName nvarchar(200) NOT NULL,StudentCode nvarchar(80) NULL,IdentityKey nvarchar(220) NOT NULL,FOREIGN KEY(BranchId,DepartmentId) REFERENCES Departments(BranchId,Id)); CREATE UNIQUE INDEX IX_Students_BranchId_IdentityKey ON Students(BranchId,IdentityKey); CREATE INDEX IX_Students_BranchId_NormalizedName ON Students(BranchId,NormalizedName); CREATE INDEX IX_Students_BranchId_DepartmentId ON Students(BranchId,DepartmentId); END""",
        """IF OBJECT_ID(N'RosterImports',N'U') IS NULL BEGIN CREATE TABLE RosterImports (Id uniqueidentifier NOT NULL PRIMARY KEY,BranchId uniqueidentifier NOT NULL,DepartmentId uniqueidentifier NOT NULL,FileHash nvarchar(64) NOT NULL,ActorId nvarchar(450) NOT NULL,Count int NOT NULL,OccurredUtc datetimeoffset NOT NULL,FOREIGN KEY(BranchId,DepartmentId) REFERENCES Departments(BranchId,Id)); CREATE UNIQUE INDEX IX_RosterImports_BranchId_FileHash ON RosterImports(BranchId,FileHash); CREATE INDEX IX_RosterImports_BranchId_DepartmentId ON RosterImports(BranchId,DepartmentId); END""",
        """IF OBJECT_ID(N'AnnualStudentRecords',N'U') IS NULL BEGIN CREATE TABLE AnnualStudentRecords (Id uniqueidentifier NOT NULL PRIMARY KEY,StudentId uniqueidentifier NOT NULL REFERENCES Students(Id),ContextHash nvarchar(64) NOT NULL,SourceHash nvarchar(64) NOT NULL,AcademicYear nvarchar(40) NULL,Stage nvarchar(40) NULL,StudyType nvarchar(40) NULL,Cohort nvarchar(40) NULL,SourceFile nvarchar(255) NOT NULL,Sheet nvarchar(128) NOT NULL,StudentRow int NOT NULL,IncompleteAttempts bit NOT NULL,GradesJson nvarchar(max) NOT NULL,ActorId nvarchar(450) NOT NULL,OccurredUtc datetimeoffset NOT NULL); CREATE UNIQUE INDEX IX_AnnualStudentRecords_StudentId_ContextHash ON AnnualStudentRecords(StudentId,ContextHash); CREATE UNIQUE INDEX IX_AnnualStudentRecords_StudentId_SourceHash ON AnnualStudentRecords(StudentId,SourceHash); END"""
    ];
}
