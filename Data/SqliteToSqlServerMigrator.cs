// أداة النقل من قاعدة SQLite القديمة إلى SQL Server؛ تعمل عند تمرير --migrate-sqlite بعد أول تشغيل للموقع.
// تنقل كل الصفوف من App_Data/smart-follow-up.db بمعرفاتها وقيمها نفسها، بما فيها الحسابات والدرجات والمحادثات التجريبية.
// الجداول التي كان مفتاحها المركب بلا عمود Id (روابط المدرسين والصلاحيات والإرشاد) تأخذ معرفها من rowid القديم،
// وهو ما كانت صفحة الإدارة تعتمده قبل إضافة عمود Id في مخطط SQL Server.
// المشغلان على الدرجات يُعطلان أثناء النقل ثم يُعاد تفعيلهما؛ البيانات القديمة اجتازت القواعد نفسها عند كتابتها.
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace SmartFollowUp.Data;

public static class SqliteToSqlServerMigrator
{
    // (جدول SQLite، عمود المفتاح في SQLite أو null لاستخدام rowid، هل يلزم IDENTITY_INSERT في SQL Server)
    private static readonly (string Table, string? IdColumn, bool Identity)[] Tables =
    [
        ("Departments","Id",true),
        ("Users","Id",true),
        ("Students","Id",false),
        ("Courses","Id",true),
        ("CourseSections","Id",true),
        ("Enrollments","Id",true),
        ("Assessments","Id",true),
        ("Grades","Id",true),
        ("StudentReflections","Id",true),
        ("Notifications","Id",true),
        ("ReflectionReplies","Id",true),
        ("ReflectionReplyNotifications","NotificationId",false),
        ("ImprovementSteps","Id",true),
        ("ImprovementProgress","Id",true),
        ("InquiryMessages","Id",true),
        ("InstructorCourses",null,true),
        ("UserPermissions",null,true),
        ("AdvisorAssignments",null,true),
        ("AdminAudit","Id",true),
        ("DemoSeedRuns","Name",false),
        ("ConversationDemoRuns","Name",false),
        ("SchemaVersions","Version",false),
    ];

    public static void Run(AcademicDatabase database)
    {
        if (!File.Exists(database.LegacySqlitePath))
        {
            Console.WriteLine($"Legacy SQLite database not found: {database.LegacySqlitePath}");
            return;
        }
        using var sqlite = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database.LegacySqlitePath, Mode = SqliteOpenMode.ReadOnly
        }.ToString());
        sqlite.Open();
        // الجداول الموجودة فعلًا في المصدر؛ ConversationDemoRuns قد يكون غائبًا إذا لم يُشغّل سكربت المحادثات القديم.
        var present = new HashSet<string>();
        using (var cmd = sqlite.CreateCommand())
        {
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
            using var r = cmd.ExecuteReader();
            while (r.Read()) present.Add(r.GetString(0));
        }
        using var target = database.OpenConnection();
        using var tx = target.BeginTransaction();
        void Execute(string sql)
        {
            using var q = target.CreateCommand(); q.Transaction = tx; q.CommandText = sql; q.ExecuteNonQuery();
        }
        try
        {
            Execute("ALTER TABLE dbo.Grades DISABLE TRIGGER ALL");
            // المسح بالمصفوعة العكسية يحترم المفاتيح الأجنبية، ثم الإدراج بترتيبها الصحيح؛ التشغيل مرة ثانية يستبدل البيانات كاملة.
            foreach (var (table, _, _) in Tables.Reverse()) Execute($"DELETE FROM dbo.{table}");
            foreach (var (table, idColumn, identity) in Tables)
            {
                if (!present.Contains(table)) continue;
                var select = idColumn is null ? $"SELECT rowid AS Id, * FROM {table}" : $"SELECT * FROM {table}";
                var columns = new List<string>();
                var rows = new List<object?[]>();
                using (var cmd = sqlite.CreateCommand())
                {
                    cmd.CommandText = select;
                    using var r = cmd.ExecuteReader();
                    for (int i = 0; i < r.FieldCount; i++) columns.Add(r.GetName(i));
                    while (r.Read())
                    {
                        var values = new object?[r.FieldCount];
                        r.GetValues(values);
                        rows.Add(values);
                    }
                }
                if (rows.Count == 0) continue;
                var insert = $"INSERT INTO dbo.{table}({string.Join(',', columns)}) VALUES({string.Join(',', columns.Select((_, i) => "@p" + i))})";
                var idIndex = columns.IndexOf(idColumn ?? "Id");
                long maxId = 0;
                if (identity) Execute($"SET IDENTITY_INSERT dbo.{table} ON");
                foreach (var values in rows)
                {
                    using var q = target.CreateCommand();
                    q.Transaction = tx; q.CommandText = insert;
                    for (int i = 0; i < columns.Count; i++) q.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
                    q.ExecuteNonQuery();
                    if (identity && idIndex >= 0 && values[idIndex] is long v && v > maxId) maxId = v;
                }
                if (identity)
                {
                    Execute($"SET IDENTITY_INSERT dbo.{table} OFF");
                    if (maxId > 0) Execute($"DBCC CHECKIDENT('dbo.{table}', RESEED, {maxId})");
                }
                Console.WriteLine($"{table}: {rows.Count} rows migrated.");
            }
        }
        finally
        {
            // إعادة التفعيل قبل الالتزام؛ إن فشل النقل فالتراجع يعيد حالة المشغلات أيضًا.
            try { Execute("ALTER TABLE dbo.Grades ENABLE TRIGGER ALL"); }
            catch (Exception ex) { Console.WriteLine("Trigger re-enable failed: " + ex.Message); }
        }
        tx.Commit();
        Console.WriteLine("Migration complete. Run the site normally; the demo accounts and grades are now in SQL Server.");
    }
}
