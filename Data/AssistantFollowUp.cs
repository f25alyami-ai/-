// يجمع خطوات التحسين وردود المدرس ورسائل الطالب للمقرر المختار.
// يعتمد الإنجاز على آخر تسجيل للطالب؛ تنفيذ الخطة لا يثبت وحده تحسن الدرجات.
// تحليل الرسائل مطابقة كلمات محددة، ولا يفهم النفي والسياق مثل النماذج التوليدية.
namespace SmartFollowUp.Data;

public sealed class AssistantFollowUp
{
    public record Step(int ReflectionId,string Title,string Period,string DueDate,bool Done,bool Recorded,string Note,string Author);
    public record Advice(int ReflectionId,string Author,string Text,string Date);
    public List<Step> Steps {get;}=[];
    public List<Advice> Suggestions {get;}=[];
    public List<Advice> StudentMessages {get;}=[];
    // يبحث عن كلمات مرتبطة بموضوعات دراسية ويعرض أدلتها؛ لا يستنتج فهمًا لغويًا عميقًا أو تشخيصًا.
    public List<string> ConversationAnalysis(){
        var findings=new List<string>();
        var rules=new[]{("المفاهيم","راجع مثالًا محلولًا واشرح المفهوم بكلماتك، ثم ناقش الجزء غير الواضح مع المدرس."),("الوقت","جرّب جلسة مذاكرة قصيرة وحدد مهمة واحدة قابلة للإنجاز."),("المسائل","سجل خطوات الحل وسبب الخطأ قبل إعادة المحاولة."),("الاختبار","استخدم اختبارًا ذاتيًا قصيرًا لتحديد المواضيع التي تحتاج مراجعة."),("ملاحظات","جهّز سؤالًا محددًا لمناقشة ملاحظات المدرس.")};
        foreach(var (keyword,action) in rules){
            var evidence=StudentMessages.FirstOrDefault(m=>m.Text.Contains(keyword));
            if(evidence is not null)findings.Add($"ورد موضوع «{keyword}» في رسالة بتاريخ {evidence.Date}. اقتراح متابعة: {action}");
        }
        if(StudentMessages.Count==0)findings.Add("لا توجد رسائل من الطالب لتحليل المحادثات في هذا المقرر.");
        else if(findings.Count==0)findings.Add("لم تتطابق الرسائل مع موضوعات التحليل الحالية؛ راجع المحادثة مع المدرس بدل استنتاج عائق غير مؤكد.");
        return findings;
    }
    public int Completed=>Steps.Count(s=>s.Done);
    public int Overdue=>Steps.Count(s=>!s.Done&&DateOnly.TryParse(s.DueDate,out var d)&&d<DateOnly.FromDateTime(DateTime.Today));
    public string Summary=>Steps.Count==0?"لا توجد خطوات تحسين مسجلة لهذا المقرر بعد.":$"أنجزت {Completed} من {Steps.Count} خطوات ({Completed*100.0/Steps.Count:0.#}%). توجد {Overdue} خطوات تجاوزت موعدها دون تسجيل إنجاز. هذا تقدم الخطة حسب إفادتك، وليس قياسًا لتحسن الدرجات.";
    // يربط الخطوات غير المنجزة وملاحظات الطالب بتوصيات المتابعة، دون اعتبار الإنجاز دليلًا على تحسن الدرجة.
    public List<string> Recommendations(){
        var result=new List<string>();
        if(Steps.Count==0)return result;
        result.Add(Summary);
        var next=Steps.Where(s=>!s.Done).OrderBy(s=>s.DueDate).FirstOrDefault();
        if(next is not null){
            result.Add($"خطوتك التالية من الخطة المشتركة: {next.Title} — الموعد {next.DueDate}. خصص جلسة قصيرة اليوم لتنفيذ جزء منها، ثم سجّل ما أنجزته في الانعكاس المرتبط.");
            if(next.Recorded)result.Add("سبق أن سجلت هذه الخطوة غير منجزة؛ ناقش العائق مع مدرسك لتقسيمها إلى خطوات أصغر أو الاتفاق على موعد مناسب.");
            if(!string.IsNullOrWhiteSpace(next.Note))result.Add($"آخر ملاحظاتك على هذه الخطوة: {next.Note}");
        }else result.Add("أنجزت جميع خطوات الخطة المسجلة. راجع النتائج مع مدرسك واتفقا على خطوة جديدة، ثم قارنا أداء التقييمات التالية؛ إكمال الخطوات وحده لا يثبت تحسن الدرجات.");
        return result;
    }
    // يجمع خطوات هذا الطالب في الشعبة وأحدث تسجيل تقدم لكل خطوة مع المحادثات والتوصيات ذات الصلة.
    public static AssistantFollowUp Load(AcademicDatabase database,string student,int section){
        var result=new AssistantFollowUp();using var c=database.OpenConnection();using var q=c.CreateCommand();
        q.Parameters.AddWithValue("@student",student);q.Parameters.AddWithValue("@section",section);
        q.CommandText="""
            SELECT r.Id,st.Title,st.Period,st.DueDate,p.Done,COALESCE(p.Note,''),u.FullName
            FROM ImprovementSteps st JOIN StudentReflections r ON r.Id=st.ReflectionId
            JOIN Assessments a ON a.Id=r.AssessmentId JOIN Users u ON u.Id=st.CreatedBy
            LEFT JOIN ImprovementProgress p ON p.Id=(SELECT MAX(p2.Id) FROM ImprovementProgress p2 WHERE p2.StepId=st.Id AND p2.StudentId=@student)
            WHERE r.StudentId=@student AND a.SectionId=@section ORDER BY st.DueDate,st.Id
            """;
        using(var rows=q.ExecuteReader())while(rows.Read())result.Steps.Add(new(rows.GetInt32(0),rows.GetString(1),rows.GetString(2),rows.GetString(3),!rows.IsDBNull(4)&&rows.GetInt32(4)==1,!rows.IsDBNull(4),rows.GetString(5),rows.GetString(6)));
        q.CommandText="""
            SELECT r.Id,u.FullName,rr.Body,rr.CreatedAt FROM ReflectionReplies rr
            JOIN StudentReflections r ON r.Id=rr.ReflectionId JOIN Assessments a ON a.Id=r.AssessmentId
            JOIN CourseSections s ON s.Id=a.SectionId JOIN Users u ON u.Id=rr.SenderId
            WHERE r.StudentId=@student AND a.SectionId=@section AND rr.SenderId=s.InstructorId AND u.Role='instructor'
            ORDER BY rr.Id DESC
            """;
        using(var rows=q.ExecuteReader())while(rows.Read())result.Suggestions.Add(new(rows.GetInt32(0),rows.GetString(1),rows.GetString(2),rows.GetString(3)));
        q.CommandText="SELECT TOP 100 r.Id,u.FullName,rr.Body,rr.CreatedAt FROM ReflectionReplies rr JOIN StudentReflections r ON r.Id=rr.ReflectionId JOIN Assessments a ON a.Id=r.AssessmentId JOIN Users u ON u.Id=rr.SenderId WHERE r.StudentId=@student AND a.SectionId=@section AND rr.SenderId=@student ORDER BY rr.Id DESC";
        using(var rows=q.ExecuteReader())while(rows.Read())result.StudentMessages.Add(new(rows.GetInt32(0),rows.GetString(1),rows.GetString(2),rows.GetString(3)));
        return result;
    }
}
