// مولد سيناريوهات أكاديمية اصطناعية لاختبار التحسن والتراجع والدرجات غير المرصودة.
// يأخذ نسخة احتياطية على الخادم ويستخدم معاملة وعلامة تشغيل لمنع تكرار الإضافة.
// يعمل عند تمرير --seed-demo؛ لا يمثل استيراد سجلات طلاب حقيقية.
using Microsoft.AspNetCore.Identity;

namespace SmartFollowUp.Data;
public static class DemoSeeder
{
    // ينشئ نسخة احتياطية على الخادم قبل الإضافة، ويستخدم علامة تشغيل لتجنب تكرار مجموعة الاختبار عند إعادة الأمر.
    public static void Run(AcademicDatabase database)
    {
        var backup = database.TryBackupDatabase();
        using var c = database.OpenConnection();
        using var tx = c.BeginTransaction();
        object? Q(string sql, params (string, object)[] args)
        {
            using var q = c.CreateCommand(); q.Transaction = tx; q.CommandText = sql;
            foreach (var (k, v) in args) q.Parameters.AddWithValue(k, v);
            return q.ExecuteScalar();
        }
        if (Q("SELECT 1 FROM dbo.DemoSeedRuns WHERE Name='academic-scenarios-v1'") is not null)
        { Console.WriteLine("Demo dataset already exists; no records changed."); return; }
        var department = Convert.ToInt32(Q("SELECT TOP 1 Id FROM dbo.Departments ORDER BY Id"));
        var teacher = Convert.ToInt32(Q("SELECT TOP 1 Id FROM dbo.Users WHERE Role='instructor' ORDER BY Id"));
        if (teacher == 0) throw new InvalidOperationException("Create an instructor first.");
        var advisor = Convert.ToInt32(Q("SELECT TOP 1 Id FROM dbo.Users WHERE Role='advisor' ORDER BY Id"));
        var names = new[] { "سارة محمد — تجريبي", "أحمد علي — تجريبي", "نورة سالم — تجريبي", "خالد حسن — تجريبي", "ريم عبدالله — تجريبي", "عمر فهد — تجريبي", "لينا يوسف — تجريبي", "ماجد إبراهيم — تجريبي" };
        var students = new List<int>(); var hasher = new PasswordHasher<string>();
        for (int i = 0; i < names.Length; i++)
        {
            string uid = "202690" + (i + 1).ToString("00"), email = $"demo.student{i + 1}@example.test";
            // A collision must roll back rather than change an existing account.
            int id = Convert.ToInt32(Q("INSERT INTO dbo.Users(FullName,Email,PasswordHash,Role,DepartmentId,UniversityIdentifier) VALUES(@name,@email,@hash,'student',@department,@uid); SELECT CAST(SCOPE_IDENTITY() AS INT)",
                ("@name", names[i]), ("@email", email), ("@hash", hasher.HashPassword(names[i], "Demo@2026!")), ("@department", department), ("@uid", uid)));
            Q("INSERT INTO dbo.Students(Id,UniversityId,Level,Bio) VALUES(@id,@uid,5,N'بيانات اصطناعية لاختبار المتابعة الأكاديمية')", ("@id", id), ("@uid", uid));
            students.Add(id);
            if (advisor > 0) Q("INSERT INTO dbo.AdvisorAssignments(AdvisorId,StudentId) VALUES(@advisor,@student)", ("@advisor", advisor), ("@student", id));
        }
        var courses = new List<int>();
        using (var q = c.CreateCommand()) { q.Transaction = tx; q.CommandText = "SELECT Id FROM dbo.Courses ORDER BY Id"; using var r = q.ExecuteReader(); while (r.Read()) courses.Add(r.GetInt32(0)); }
        foreach (var course in courses)
        {
            if (Q("SELECT 1 FROM dbo.CourseSections WHERE CourseId=@course", ("@course", course)) is null)
            {
                Q("IF NOT EXISTS(SELECT 1 FROM dbo.InstructorCourses WHERE InstructorId=@teacher AND CourseId=@course) INSERT INTO dbo.InstructorCourses(InstructorId,CourseId) VALUES(@teacher,@course)",
                    ("@teacher", teacher), ("@course", course));
                Q("INSERT INTO dbo.CourseSections(CourseId,SectionCode,Semester,Year,InstructorId) VALUES(@course,N'DEMO',N'الأول',2026,@teacher)", ("@course", course), ("@teacher", teacher));
            }
        }
        var sections = new List<(int Id, int Teacher)>();
        using (var q = c.CreateCommand()) { q.Transaction = tx; q.CommandText = "SELECT Id,InstructorId FROM dbo.CourseSections ORDER BY Id"; using var r = q.ExecuteReader(); while (r.Read()) sections.Add((r.GetInt32(0), r.GetInt32(1))); }
        int assessmentsAdded = 0, gradesAdded = 0;
        foreach (var section in sections)
        {
            foreach (var student in students) Q("INSERT INTO dbo.Enrollments(SectionId,StudentId) VALUES(@section,@student)", ("@section", section.Id), ("@student", student));
            var remainder = 100 - Convert.ToDouble(Q("SELECT COALESCE(SUM(WeightPercentage),0) FROM dbo.Assessments WHERE SectionId=@section", ("@section", section.Id)));
            if (remainder > 0.001)
            {
                var types = new[] { "quiz", "quiz", "quiz", "assignment", "midterm", "final" };
                var titles = new[] { "اختبار قصير 1 — تجريبي", "اختبار قصير 2 — تجريبي", "اختبار قصير 3 — تجريبي", "واجب تطبيقي — تجريبي", "اختبار منتصف الفصل — تجريبي", "اختبار نهائي — تجريبي" };
                var dates = new[] { "2026-09-01", "2026-09-08", "2026-09-15", "2026-09-16", "2026-09-18", "2026-12-01" };
                var fractions = new[] { .1, .1, .1, .15, .25, .3 }; double assigned = 0;
                for (int j = 0; j < 6; j++)
                {
                    double weight = j == 5 ? remainder - assigned : Math.Round(remainder * fractions[j], 6); assigned += weight;
                    Q("INSERT INTO dbo.Assessments(SectionId,Type,Title,Date,MaxScore,WeightPercentage) VALUES(@section,@type,@title,@date,@max,@weight)",
                        ("@section", section.Id), ("@type", types[j]), ("@title", titles[j]), ("@date", dates[j]), ("@max", j < 3 ? 20 : 100), ("@weight", weight)); assessmentsAdded++;
                }
            }
            var items = new List<(int Id, string Type, string Title, double Max)>();
            using (var q = c.CreateCommand()) { q.Transaction = tx; q.CommandText = "SELECT Id,Type,Title,MaxScore FROM dbo.Assessments WHERE SectionId=@section ORDER BY Date,Id"; q.Parameters.AddWithValue("@section", section.Id); using var r = q.ExecuteReader(); while (r.Read()) items.Add((r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetDouble(3))); }
            var enrolled = new List<int>(); using (var q = c.CreateCommand()) { q.Transaction = tx; q.CommandText = "SELECT StudentId FROM dbo.Enrollments WHERE SectionId=@section AND Status='active'"; q.Parameters.AddWithValue("@section", section.Id); using var r = q.ExecuteReader(); while (r.Read()) enrolled.Add(r.GetInt32(0)); }
            foreach (var student in enrolled)
            {
                int pattern = students.IndexOf(student); if (pattern < 0) pattern = section.Id % 3;
                foreach (var item in items)
                {
                    bool ours = item.Title.EndsWith("— تجريبي");
                    // Existing students receive only newly created test assessment grades.
                    if (!ours && !students.Contains(student)) continue;
                    if (item.Type == "final") continue;
                    if (pattern == 7 && item.Type == "assignment") continue; // Unrecorded, not zero.
                    int quizIndex = item.Title.Contains("قصير 2") ? 1 : item.Title.Contains("قصير 3") ? 2 : 0;
                    var percentage = pattern switch { 0 => 55 + quizIndex * 15, 1 => 90 - quizIndex * 18, 2 => 92 + quizIndex * 2, 3 => 40 + quizIndex * 3, 4 => 75 + quizIndex * 2, 5 => quizIndex == 1 ? 50 : 82, 6 => item.Type == "quiz" ? 58 : 90, _ => 70 };
                    var count = Convert.ToInt32(Q("SELECT COUNT(*) FROM dbo.Grades WHERE AssessmentId=@assessment AND StudentId=@student", ("@assessment", item.Id), ("@student", student)));
                    if (count == 0) { Q("INSERT INTO dbo.Grades(AssessmentId,StudentId,Score,EnteredBy) VALUES(@assessment,@student,@score,@teacher)", ("@assessment", item.Id), ("@student", student), ("@score", Math.Round(item.Max * percentage / 100.0, 2)), ("@teacher", section.Teacher)); gradesAdded++; }
                    if (ours && item.Title.Contains("قصير 3") && Q("SELECT 1 FROM dbo.StudentReflections WHERE StudentId=@student AND AssessmentId=@assessment", ("@student", student), ("@assessment", item.Id)) is null)
                        Q("INSERT INTO dbo.StudentReflections(StudentId,AssessmentId,PerformanceLevel,ReasonText) VALUES(@student,@assessment,@level,@reason)",
                            ("@student", student), ("@assessment", item.Id), ("@level", percentage < 60 ? "weak" : "good"), ("@reason", "انعكاس تجريبي: أحتاج إلى مراجعة أخطائي والتدرب على أسئلة مشابهة قبل التقييم التالي."));
                }
            }
        }
        foreach (var student in students) Q("INSERT INTO dbo.Notifications(UserId,Title,Body,Type) VALUES(@student,N'بيانات اختبار أكاديمية',N'أضيفت درجات تجريبية لاختبار التحليل وخطة المذاكرة. افتح المساعد الأكاديمي.',N'update')", ("@student", student));
        Q("INSERT INTO dbo.DemoSeedRuns(Name) VALUES('academic-scenarios-v1')"); tx.Commit();
        Console.WriteLine($"Added {students.Count} students, {assessmentsAdded} assessments, {gradesAdded} grades across {sections.Count} sections and {courses.Count} courses. Backup: {(backup.Length > 0 ? backup : "skipped")}");
    }
}
