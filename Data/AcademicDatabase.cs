// طبقة SQL Server المشتركة: تنشئ قاعدة البيانات والجداول وتعبئ البيانات التجريبية عند بدء التشغيل.
// سلسلة الاتصال تُقرأ من متغير البيئة SMARTFOLLOWUP_SQLSERVER ثم ConnectionStrings:Default ثم LocalDB للتطوير المحلي.
// كل بند بناء (جدول أو فهرس أو مشغل) يُنفذ في دفعة مستقلة بعد فحص وجوده؛ المعاملة تجمع التهيئة حتى لا تبقى قاعدة نصف محدثة.
// التواريخ تُخزن نصًا بنفس صيغة النسخة السابقة: CURRENT_TIMESTAMP أصبحت CONVERT(varchar(19),SYSUTCDATETIME(),120) أي نص UTC.
// قيود الجداول ومشغلات INSTEAD OF تمنع الدرجات غير الصالحة؛ صلاحيات المستخدم تُفحص أيضًا في صفحات الخادم.
// بيانات البداية تجريبية بكلمة مرور العرض المعروفة؛ ليست إعدادات إنتاج آمنة.
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace SmartFollowUp.Data;

public sealed class AcademicDatabase(IConfiguration configuration, IWebHostEnvironment environment)
{
    public string ConnectionString { get; } = ResolveConnectionString(configuration);
    public string CatalogName { get; } = new SqlConnectionStringBuilder(ResolveConnectionString(configuration)).InitialCatalog is { Length: > 0 } catalog ? catalog : "SmartFollowUp";
    // مسار القاعدة القديمة لأداة النقل؛ ومجلد النسخ الاحتياطية ومفاتيح حماية الجلسات.
    public string LegacySqlitePath => Path.Combine(environment.ContentRootPath, "App_Data", "smart-follow-up.db");
    public string BackupDirectory => Path.Combine(environment.ContentRootPath, "App_Data");

    // ترتيب القرار: متغير البيئة SMARTFOLLOWUP_SQLSERVER، ثم ConnectionStrings:Default في appsettings.json، ثم LocalDB للتطوير.
    private static string ResolveConnectionString(IConfiguration configuration) =>
        Environment.GetEnvironmentVariable("SMARTFOLLOWUP_SQLSERVER") is { Length: > 0 } fromEnvironment ? fromEnvironment
        : configuration.GetConnectionString("Default") is { Length: > 0 } fromConfiguration ? fromConfiguration
        : @"Server=(localdb)\MSSQLLocalDB;Database=SmartFollowUp;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=30";

    // يفتح اتصالًا مستقلًا؛ قيود المفاتيح الأجنبية مفروضة افتراضيًا في SQL Server دون إعداد إضافي.
    public SqlConnection OpenConnection()
    {
        var connection = new SqlConnection(ConnectionString);
        connection.Open();
        return connection;
    }

    // نسخة احتياطية إلى قرص الخادم قبل العمليات الجدّية؛ تعود فارغة مع رسالة إن لم تتوفر صلاحية BACKUP أو القرص.
    public string TryBackupDatabase()
    {
        var backupPath = Path.Combine(BackupDirectory, $"smart-follow-up-db-before-{DateTime.UtcNow:yyyyMMddHHmmss}.bak");
        try
        {
            using var connection = OpenConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "BACKUP DATABASE [" + CatalogName.Replace("]", "]]") + "] TO DISK=@path WITH INIT";
            command.Parameters.AddWithValue("@path", backupPath);
            command.ExecuteNonQuery();
            return backupPath;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Backup skipped: " + ex.Message);
            return "";
        }
    }

    // ينشئ قاعدة البيانات إن لم توجد، ثم الجداول والفهارس والمشغلات والتعبئة داخل معاملة واحدة؛ الفشل يمنع تهيئة جزئية.
    public void Initialize()
    {
        Directory.CreateDirectory(BackupDirectory);
        EnsureDatabaseExists();
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // فحص الوجود وتنفيذ البناء في دفعتين مستقلتين؛ CREATE TRIGGER يجب أن يكون البيان الوحيد في دفعته، والفهارس تُبنى بعد جداولها.
        void CreateIfMissing(string existenceQuery, string definition)
        {
            command.CommandText = existenceQuery;
            if (Convert.ToInt32(command.ExecuteScalar()) != 0) return;
            command.CommandText = definition;
            command.ExecuteNonQuery();
        }
        foreach (var (existenceQuery, definition) in Objects) CreateIfMissing(existenceQuery, definition);
        command.CommandText = "SELECT COUNT(*) FROM dbo.Users";
        if (Convert.ToInt64(command.ExecuteScalar()) == 0) Seed(command);
        transaction.Commit();
    }

    // إنشاء القاعدة على الخادم بترتيب عربي غير حساس لحالة الأحرف بدل COLLATE NOCASE السابق.
    private void EnsureDatabaseExists()
    {
        var masterBuilder = new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master", ConnectTimeout = 30 };
        using var connection = new SqlConnection(masterBuilder.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "IF DB_ID(@catalog) IS NULL CREATE DATABASE [" + CatalogName.Replace("]", "]]") + "] COLLATE Arabic_CI_AS";
        command.Parameters.AddWithValue("@catalog", CatalogName);
        command.ExecuteNonQuery();
    }

    // صلاحية تعديل الدرجات والتقييمات محصورة بمدير النظام؛ لا تكفي إخفاء الأزرار للحماية.
    public bool HasPermission(string userId, string permission)
    {
        using var c = OpenConnection(); using var q = c.CreateCommand();
        q.CommandText = "SELECT 1 FROM dbo.Users WHERE Id=@user AND Role='admin' AND @permission IN ('assessments','grades')";
        q.Parameters.AddWithValue("@user", userId); q.Parameters.AddWithValue("@permission", permission);
        return Convert.ToInt32(q.ExecuteScalar()) == 1;
    }

    // تعبئة البيانات التجريبية نفسها من النسخة السابقة بمعرفات صريحة؛ IDENTITY_INSERT يسمح بإدراج قيم محددة في أعمدة IDENTITY.
    private void Seed(SqlCommand command)
    {
        var hasher = new PasswordHasher<string>();
        // كلمة مرور العرض الموثقة كما في النسخة السابقة؛ ليست بابًا خلفيًا لأن الحسابات تجريبية وتُستبدل قبل النشر.
        command.CommandText = """
            SET IDENTITY_INSERT dbo.Departments ON;
            INSERT INTO dbo.Departments(Id,Name) VALUES(1,N'علوم الحاسب');
            SET IDENTITY_INSERT dbo.Departments OFF;
            DBCC CHECKIDENT('dbo.Departments', RESEED, 1);
            SET IDENTITY_INSERT dbo.Users ON;
            INSERT INTO dbo.Users(Id,FullName,Email,PasswordHash,Role,DepartmentId,UniversityIdentifier) VALUES
              (1,N'هند أحمد',N'student@example.test',@hash1,N'student',1,N'20260001'),
              (2,N'د. خالد العتيبي',N'instructor@example.test',@hash2,N'instructor',1,N'20260002'),
              (3,N'أ. نورة القحطاني',N'advisor@example.test',@hash3,N'advisor',1,N'20260003'),
              (4,N'مدير النظام',N'admin@example.test',@hash4,N'admin',1,N'20260004');
            SET IDENTITY_INSERT dbo.Users OFF;
            DBCC CHECKIDENT('dbo.Users', RESEED, 4);
            """;
        command.Parameters.AddWithValue("@hash1", hasher.HashPassword("student", "Demo@2026!"));
        command.Parameters.AddWithValue("@hash2", hasher.HashPassword("instructor", "Demo@2026!"));
        command.Parameters.AddWithValue("@hash3", hasher.HashPassword("advisor", "Demo@2026!"));
        command.Parameters.AddWithValue("@hash4", hasher.HashPassword("admin", "Demo@2026!"));
        command.ExecuteNonQuery();
        command.Parameters.Clear();
        command.CommandText = """
            SET IDENTITY_INSERT dbo.Courses ON;
            INSERT INTO dbo.Courses(Id,Code,Name,CreditHours,DepartmentId) VALUES
              (1,N'CS 241',N'هياكل البيانات',3,1),(2,N'CS 315',N'هندسة البرمجيات',3,1),(3,N'CS 312',N'قواعد البيانات',3,1);
            SET IDENTITY_INSERT dbo.Courses OFF;
            DBCC CHECKIDENT('dbo.Courses', RESEED, 3);
            INSERT INTO dbo.InstructorCourses(InstructorId,CourseId) VALUES(2,1),(2,2),(2,3);
            SET IDENTITY_INSERT dbo.CourseSections ON;
            INSERT INTO dbo.CourseSections(Id,CourseId,SectionCode,Semester,Year,InstructorId) VALUES
              (1,1,N'02',N'الأول',2026,2),(2,2,N'01',N'الأول',2026,2),(3,3,N'03',N'الأول',2026,2);
            SET IDENTITY_INSERT dbo.CourseSections OFF;
            DBCC CHECKIDENT('dbo.CourseSections', RESEED, 3);
            INSERT INTO dbo.Students(Id,UniversityId,Level,Gpa) VALUES(1,N'20260001',5,4.42);
            INSERT INTO dbo.AdvisorAssignments(AdvisorId,StudentId) VALUES(3,1);
            INSERT INTO dbo.Enrollments(SectionId,StudentId) VALUES(1,1),(2,1),(3,1);
            SET IDENTITY_INSERT dbo.Assessments ON;
            INSERT INTO dbo.Assessments(Id,SectionId,Type,Title,Date,MaxScore,WeightPercentage) VALUES
              (1,1,N'quiz',N'الاختبار القصير',N'2026-09-17',100,20),
              (2,2,N'project',N'مشروع هندسة البرمجيات',N'2026-09-16',100,30),
              (3,3,N'quiz',N'اختبار قواعد البيانات',N'2026-09-15',100,20);
            SET IDENTITY_INSERT dbo.Assessments OFF;
            DBCC CHECKIDENT('dbo.Assessments', RESEED, 3);
            INSERT INTO dbo.Grades(AssessmentId,StudentId,Score,EnteredBy) VALUES(1,1,72,2),(2,1,91,2),(3,1,85,2);
            INSERT INTO dbo.StudentReflections(StudentId,AssessmentId,PerformanceLevel,ReasonText)
              VALUES(1,1,N'weak',N'أحتاج إلى مراجعة القوائم المرتبطة والتدرب على حل الأسئلة.');
            INSERT INTO dbo.Notifications(UserId,Title,Body,Type) VALUES
              (1,N'متابعة هياكل البيانات',N'راجع نتيجة الاختبار القصير مع المرشد الأكاديمي.',N'alert'),
              (1,N'اعتماد درجة المشروع',N'تم تسجيل درجة مشروع هندسة البرمجيات.',N'update'),
              (3,N'طالب يحتاج متابعة',N'هند أحمد تحتاج متابعة في هياكل البيانات.',N'alert');
            INSERT INTO dbo.SchemaVersions(Version) VALUES(1),(2),(3),(4),(5),(6),(7);
            """;
        command.ExecuteNonQuery();
    }

    // فحص الوجود يعمل في دفعة وتعريف البناء في دفعة أخرى؛ الترتيب يحترم المفاتيح الأجنبية.
    private static string TableExists(string table) =>
        $"SELECT CASE WHEN OBJECT_ID(N'dbo.{table}',N'U') IS NULL THEN 0 ELSE 1 END";
    private static string IndexExists(string table, string index) =>
        $"SELECT CASE WHEN EXISTS(SELECT 1 FROM sys.indexes WHERE name = N'{index}' AND object_id = OBJECT_ID(N'dbo.{table}')) THEN 1 ELSE 0 END";
    private static string TriggerExists(string trigger) =>
        $"SELECT CASE WHEN EXISTS(SELECT 1 FROM sys.triggers WHERE name = N'{trigger}') THEN 1 ELSE 0 END";

    private static readonly (string Exists, string Definition)[] Objects =
    [
        (TableExists("SchemaVersions"), """
            CREATE TABLE dbo.SchemaVersions(
              Version INT NOT NULL PRIMARY KEY,
              AppliedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("Departments"), """
            CREATE TABLE dbo.Departments(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              Name NVARCHAR(200) NOT NULL UNIQUE)
            """),
        (TableExists("Users"), """
            CREATE TABLE dbo.Users(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              FullName NVARCHAR(200) NOT NULL,
              Email NVARCHAR(256) NOT NULL UNIQUE,
              PasswordHash NVARCHAR(500) NOT NULL,
              Role NVARCHAR(20) NOT NULL CHECK(Role IN ('student','instructor','advisor','admin')),
              DepartmentId INT NULL REFERENCES dbo.Departments(Id),
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120),
              LastLogin NVARCHAR(19) NULL,
              UniversityIdentifier NVARCHAR(50) NULL)
            """),
        (TableExists("Students"), """
            CREATE TABLE dbo.Students(
              Id INT NOT NULL PRIMARY KEY REFERENCES dbo.Users(Id),
              UniversityId NVARCHAR(50) NOT NULL UNIQUE,
              Level INT NOT NULL CHECK(Level > 0),
              Gpa FLOAT NULL CHECK(Gpa BETWEEN 0 AND 5),
              Bio NVARCHAR(MAX) NULL)
            """),
        (TableExists("AdvisorAssignments"), """
            CREATE TABLE dbo.AdvisorAssignments(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              AdvisorId INT NOT NULL REFERENCES dbo.Users(Id),
              StudentId INT NOT NULL REFERENCES dbo.Students(Id),
              UNIQUE(AdvisorId,StudentId))
            """),
        (TableExists("Courses"), """
            CREATE TABLE dbo.Courses(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              Code NVARCHAR(50) NOT NULL UNIQUE,
              Name NVARCHAR(200) NOT NULL,
              CreditHours INT NOT NULL CHECK(CreditHours > 0),
              DepartmentId INT NULL REFERENCES dbo.Departments(Id))
            """),
        (TableExists("CourseSections"), """
            CREATE TABLE dbo.CourseSections(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              CourseId INT NOT NULL REFERENCES dbo.Courses(Id),
              SectionCode NVARCHAR(50) NOT NULL,
              Semester NVARCHAR(50) NOT NULL,
              Year INT NOT NULL,
              InstructorId INT NOT NULL REFERENCES dbo.Users(Id),
              UNIQUE(CourseId,SectionCode,Semester,Year))
            """),
        (TableExists("Enrollments"), """
            CREATE TABLE dbo.Enrollments(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              SectionId INT NOT NULL REFERENCES dbo.CourseSections(Id),
              StudentId INT NOT NULL REFERENCES dbo.Students(Id),
              Status NVARCHAR(20) NOT NULL DEFAULT 'active' CHECK(Status IN ('active','withdrawn','excused','completed')),
              UNIQUE(SectionId,StudentId))
            """),
        (TableExists("Assessments"), """
            CREATE TABLE dbo.Assessments(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              SectionId INT NOT NULL REFERENCES dbo.CourseSections(Id),
              Type NVARCHAR(20) NOT NULL CHECK(Type IN ('quiz','assignment','midterm','final','project')),
              Title NVARCHAR(300) NOT NULL,
              Date NVARCHAR(10) NOT NULL,
              MaxScore FLOAT NOT NULL CHECK(MaxScore > 0),
              WeightPercentage FLOAT NOT NULL CHECK(WeightPercentage > 0 AND WeightPercentage <= 100))
            """),
        (TableExists("Grades"), """
            CREATE TABLE dbo.Grades(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              AssessmentId INT NOT NULL REFERENCES dbo.Assessments(Id),
              StudentId INT NOT NULL REFERENCES dbo.Students(Id),
              Score FLOAT NOT NULL CHECK(Score >= 0),
              EnteredBy INT NOT NULL REFERENCES dbo.Users(Id),
              EnteredAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120),
              UNIQUE(AssessmentId,StudentId))
            """),
        (TableExists("StudentReflections"), """
            CREATE TABLE dbo.StudentReflections(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              StudentId INT NOT NULL REFERENCES dbo.Students(Id),
              AssessmentId INT NOT NULL REFERENCES dbo.Assessments(Id),
              PerformanceLevel NVARCHAR(20) NOT NULL CHECK(PerformanceLevel IN ('excellent','good','weak')),
              ReasonText NVARCHAR(2000) NOT NULL,
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120),
              UNIQUE(StudentId,AssessmentId))
            """),
        (TableExists("Notifications"), """
            CREATE TABLE dbo.Notifications(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              UserId INT NOT NULL REFERENCES dbo.Users(Id),
              Title NVARCHAR(500) NOT NULL,
              Body NVARCHAR(MAX) NOT NULL,
              Type NVARCHAR(20) NOT NULL CHECK(Type IN ('alert','reminder','update')),
              IsRead INT NOT NULL DEFAULT 0 CHECK(IsRead IN (0,1)),
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("ReflectionReplies"), """
            CREATE TABLE dbo.ReflectionReplies(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              ReflectionId INT NOT NULL REFERENCES dbo.StudentReflections(Id),
              SenderId INT NOT NULL REFERENCES dbo.Users(Id),
              Body NVARCHAR(4000) NOT NULL CHECK(LEN(LTRIM(RTRIM(Body))) BETWEEN 1 AND 4000),
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("ReflectionReplyNotifications"), """
            CREATE TABLE dbo.ReflectionReplyNotifications(
              NotificationId INT NOT NULL PRIMARY KEY REFERENCES dbo.Notifications(Id),
              ReflectionId INT NOT NULL REFERENCES dbo.StudentReflections(Id))
            """),
        (TableExists("ImprovementSteps"), """
            CREATE TABLE dbo.ImprovementSteps(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              ReflectionId INT NOT NULL REFERENCES dbo.StudentReflections(Id),
              CreatedBy INT NOT NULL REFERENCES dbo.Users(Id),
              Title NVARCHAR(500) NOT NULL CHECK(LEN(LTRIM(RTRIM(Title))) BETWEEN 1 AND 500),
              Period NVARCHAR(20) NOT NULL CHECK(Period IN ('daily','weekly','monthly')),
              DueDate NVARCHAR(10) NOT NULL,
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("ImprovementProgress"), """
            CREATE TABLE dbo.ImprovementProgress(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              StepId INT NOT NULL REFERENCES dbo.ImprovementSteps(Id),
              StudentId INT NOT NULL REFERENCES dbo.Students(Id),
              Done INT NOT NULL CHECK(Done IN (0,1)),
              Note NVARCHAR(2000) NOT NULL CHECK(LEN(Note) <= 2000),
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("InquiryMessages"), """
            CREATE TABLE dbo.InquiryMessages(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              StudentId INT NOT NULL REFERENCES dbo.Students(Id),
              AdvisorId INT NOT NULL REFERENCES dbo.Users(Id),
              SenderId INT NOT NULL REFERENCES dbo.Users(Id),
              Ciphertext NVARCHAR(MAX) NOT NULL,
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("InstructorCourses"), """
            CREATE TABLE dbo.InstructorCourses(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              InstructorId INT NOT NULL REFERENCES dbo.Users(Id),
              CourseId INT NOT NULL REFERENCES dbo.Courses(Id),
              UNIQUE(InstructorId,CourseId))
            """),
        (TableExists("UserPermissions"), """
            CREATE TABLE dbo.UserPermissions(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              UserId INT NOT NULL REFERENCES dbo.Users(Id),
              Permission NVARCHAR(20) NOT NULL CHECK(Permission IN ('assessments','grades')),
              Allowed INT NOT NULL CHECK(Allowed IN (0,1)),
              UNIQUE(UserId,Permission))
            """),
        (TableExists("AdminAudit"), """
            CREATE TABLE dbo.AdminAudit(
              Id INT NOT NULL IDENTITY(1,1) PRIMARY KEY,
              ActorId INT NOT NULL REFERENCES dbo.Users(Id),
              Action NVARCHAR(1000) NOT NULL,
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("DemoSeedRuns"), """
            CREATE TABLE dbo.DemoSeedRuns(
              Name NVARCHAR(100) NOT NULL PRIMARY KEY,
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (TableExists("ConversationDemoRuns"), """
            CREATE TABLE dbo.ConversationDemoRuns(
              Name NVARCHAR(100) NOT NULL PRIMARY KEY,
              CreatedAt NVARCHAR(19) NOT NULL DEFAULT CONVERT(varchar(19),SYSUTCDATETIME(),120))
            """),
        (IndexExists("CourseSections","IX_Sections_Instructor"), "CREATE INDEX IX_Sections_Instructor ON dbo.CourseSections(InstructorId)"),
        (IndexExists("Enrollments","IX_Enrollments_Student"), "CREATE INDEX IX_Enrollments_Student ON dbo.Enrollments(StudentId)"),
        (IndexExists("Grades","IX_Grades_Student"), "CREATE INDEX IX_Grades_Student ON dbo.Grades(StudentId)"),
        (IndexExists("Assessments","IX_Assessments_Section"), "CREATE INDEX IX_Assessments_Section ON dbo.Assessments(SectionId)"),
        (IndexExists("Notifications","IX_Notifications_User"), "CREATE INDEX IX_Notifications_User ON dbo.Notifications(UserId,IsRead)"),
        (IndexExists("ReflectionReplies","IX_ReflectionReplies_Reflection"), "CREATE INDEX IX_ReflectionReplies_Reflection ON dbo.ReflectionReplies(ReflectionId,Id)"),
        (IndexExists("ImprovementSteps","IX_ImprovementSteps_Reflection"), "CREATE INDEX IX_ImprovementSteps_Reflection ON dbo.ImprovementSteps(ReflectionId)"),
        (IndexExists("ImprovementProgress","IX_ImprovementProgress_Step"), "CREATE INDEX IX_ImprovementProgress_Step ON dbo.ImprovementProgress(StepId,Id)"),
        (IndexExists("InquiryMessages","IX_InquiryConversation"), "CREATE INDEX IX_InquiryConversation ON dbo.InquiryMessages(StudentId,AdvisorId,Id)"),
        (IndexExists("Users","IX_Users_UniversityIdentifier"), "CREATE UNIQUE INDEX IX_Users_UniversityIdentifier ON dbo.Users(UniversityIdentifier)"),
        // SQL Server لا يملك مشغلات BEFORE؛ المشغل INSTEAD OF يفحص الصفوف القادمة ثم يدرجها بنفسه، وTHROW يمنع الإدراج عند الخطأ.
        (TriggerExists("Grade_Insert_Validation"), """
            CREATE TRIGGER dbo.Grade_Insert_Validation ON dbo.Grades INSTEAD OF INSERT AS
            BEGIN
              SET NOCOUNT ON;
              IF EXISTS(SELECT 1 FROM inserted i WHERE i.Score > (SELECT a.MaxScore FROM dbo.Assessments a WHERE a.Id = i.AssessmentId))
              BEGIN
                ;THROW 50001, N'Score exceeds maximum', 1;
              END
              IF EXISTS(SELECT 1 FROM inserted i WHERE NOT EXISTS(
                  SELECT 1 FROM dbo.Enrollments e JOIN dbo.Assessments a ON a.SectionId = e.SectionId
                  WHERE a.Id = i.AssessmentId AND e.StudentId = i.StudentId AND e.Status = 'active'))
              BEGIN
                ;THROW 50002, N'Student is not enrolled', 1;
              END
              INSERT INTO dbo.Grades(AssessmentId,StudentId,Score,EnteredBy,EnteredAt)
              SELECT i.AssessmentId, i.StudentId, i.Score, i.EnteredBy, i.EnteredAt FROM inserted i;
            END
            """),
        (TriggerExists("Grade_Update_Validation"), """
            CREATE TRIGGER dbo.Grade_Update_Validation ON dbo.Grades INSTEAD OF UPDATE AS
            BEGIN
              SET NOCOUNT ON;
              IF EXISTS(SELECT 1 FROM inserted i WHERE i.Score > (SELECT a.MaxScore FROM dbo.Assessments a WHERE a.Id = i.AssessmentId))
              BEGIN
                ;THROW 50001, N'Score exceeds maximum', 1;
              END
              IF EXISTS(SELECT 1 FROM inserted i WHERE NOT EXISTS(
                  SELECT 1 FROM dbo.Enrollments e JOIN dbo.Assessments a ON a.SectionId = e.SectionId
                  WHERE a.Id = i.AssessmentId AND e.StudentId = i.StudentId AND e.Status = 'active'))
              BEGIN
                ;THROW 50002, N'Student is not enrolled', 1;
              END
              UPDATE g SET Score = i.Score, EnteredBy = i.EnteredBy, EnteredAt = i.EnteredAt
              FROM dbo.Grades g JOIN inserted i ON i.Id = g.Id;
            END
            """),
    ];
}
