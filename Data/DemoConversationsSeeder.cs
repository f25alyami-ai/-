// بديل C# لسكربت seed_conversations.py: يضيف 300 سجل تجريبي من توصيات ورسائل وخطوات موزعة على طلاب العرض.
// يستخدم علامة تشغيل لمنع التكرار؛ يعمل ضمن --seed-demo بعد إضافة الطلاب التجريبيين.
// المحتوى نفسه من النسخة السابقة: 100 توصية، و100 رسالة طالب، و100 خطوة، مع انعكاسات داعمة عند الحاجة فقط.
namespace SmartFollowUp.Data;

public static class DemoConversationsSeeder
{
    public static void Run(AcademicDatabase database)
    {
        using var c = database.OpenConnection();
        using var tx = c.BeginTransaction();
        object? Q(string sql, params (string, object)[] args)
        {
            using var q = c.CreateCommand(); q.Transaction = tx; q.CommandText = sql;
            foreach (var (k, v) in args) q.Parameters.AddWithValue(k, v);
            return q.ExecuteScalar();
        }
        if (Q("SELECT 1 FROM dbo.ConversationDemoRuns WHERE Name='conversations-300-v1'") is not null)
        { Console.WriteLine("Conversations already seeded; no duplicates added."); return; }
        var links = new List<(int Student, int Section, int Teacher, int Assessment)>();
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = """
                SELECT e.StudentId, s.Id, s.InstructorId, MIN(a.Id) AS AssessmentId
                FROM dbo.Enrollments e JOIN dbo.Users u ON u.Id = e.StudentId
                JOIN dbo.CourseSections s ON s.Id = e.SectionId JOIN dbo.Assessments a ON a.SectionId = s.Id
                WHERE e.Status = 'active' AND (u.Email = 'student@example.test' OR u.Email LIKE 'demo.student[1-8]@example.test')
                GROUP BY e.StudentId, s.Id, s.InstructorId ORDER BY e.StudentId, s.Id
                """;
            using var r = q.ExecuteReader();
            while (r.Read()) links.Add((r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)));
        }
        var demoStudents = links.Select(l => l.Student).Distinct().ToList();
        if (demoStudents.Count < 2) throw new InvalidOperationException("Need several demo students; run the base seeding first.");
        var scenarios = new (string Issue, string Advice, string Step)[]
        {
            ("أواجه صعوبة في فهم المفاهيم الأساسية","راجع المفاهيم ثم اشرح مثالًا بكلماتك","تلخيص مفهوم وحل مثال"),
            ("أحتاج إلى تنظيم الوقت للمذاكرة","قسّم وقت المذاكرة إلى جلسات قصيرة مع استراحة","جلسة مراجعة لمدة 25 دقيقة"),
            ("أخطئ في حل المسائل التطبيقية","حل المسائل بالتدرج وسجل سبب كل خطأ","حل ثلاث مسائل ومراجعة الأخطاء"),
            ("أحتاج مراجعة قبل الاختبار","ابدأ بأسئلة قصيرة ثم راجع المواضيع الأضعف","اختبار ذاتي من خمسة أسئلة"),
            ("أحتاج توضيح ملاحظات المدرس","ناقش السؤال المحدد في الساعات المكتبية","تجهيز سؤالين للساعات المكتبية"),
        };
        var periods = new[] { "daily", "weekly", "monthly" };
        for (int i = 0; i < 100; i++)
        {
            var (student, section, teacher, assessment) = links[i % links.Count];
            // انعكاس داعم يُنشأ فقط إن لم يوجد؛ قيد UNIQUE(StudentId,AssessmentId) يمنع التكرار.
            if (Q("SELECT 1 FROM dbo.StudentReflections WHERE StudentId=@student AND AssessmentId=@assessment",
                ("@student", student), ("@assessment", assessment)) is null)
                Q("INSERT INTO dbo.StudentReflections(StudentId,AssessmentId,PerformanceLevel,ReasonText) VALUES(@student,@assessment,'weak',N'[تجريبي] أريد تحسين أدائي ومتابعة خطة المذاكرة')",
                    ("@student", student), ("@assessment", assessment));
            var rid = Convert.ToInt32(Q("SELECT Id FROM dbo.StudentReflections WHERE StudentId=@student AND AssessmentId=@assessment",
                ("@student", student), ("@assessment", assessment)));
            var (issue, advice, step) = scenarios[i % scenarios.Length];
            var label = $"[تجريبي {i + 1:000}] ";
            Q("INSERT INTO dbo.ReflectionReplies(ReflectionId,SenderId,Body) VALUES(@rid,@sender,@body)",
                ("@rid", rid), ("@sender", student), ("@body", label + issue));
            Q("INSERT INTO dbo.ReflectionReplies(ReflectionId,SenderId,Body) VALUES(@rid,@sender,@body)",
                ("@rid", rid), ("@sender", teacher), ("@body", label + advice));
            var due = DateTime.Today.AddDays((i % 15) - 5).ToString("yyyy-MM-dd");
            Q("INSERT INTO dbo.ImprovementSteps(ReflectionId,CreatedBy,Title,Period,DueDate) VALUES(@rid,@teacher,@title,@period,@due)",
                ("@rid", rid), ("@teacher", teacher), ("@title", label + step), ("@period", periods[i % 3]), ("@due", due));
        }
        Q("INSERT INTO dbo.ConversationDemoRuns(Name) VALUES('conversations-300-v1')");
        tx.Commit();
        Console.WriteLine($"Added 100 recommendations + 100 student messages + 100 steps across {demoStudents.Count} students.");
    }
}
