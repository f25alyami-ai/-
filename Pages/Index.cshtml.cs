// يحمل بيانات لوحة المتابعة حسب المستخدم الحالي ودوره ونطاق علاقاته.
// متوسط اللوحة حسابي لنسب الدرجات، بينما متوسط المساعد موزون؛ كلاهما ليس المعدل التراكمي.
// معالجات POST تحفظ قراءة التنبيه أو الانعكاس أو حالة التسجيل بعد التحقق من الصلاحية.
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;
namespace SmartFollowUp.Pages;
public class IndexModel(AcademicDatabase database):PageModel
{
    public string Role => User.FindFirstValue(ClaimTypes.Role)!;
    public string RoleName => Role switch {"student"=>"الطالب","instructor"=>"عضو هيئة التدريس","advisor"=>"المرشد الأكاديمي",_=>"مدير النظام"};
    public List<Dictionary<string,string>> Courses {get;private set;}=[];
    public List<Dictionary<string,string>> Grades {get;private set;}=[];
    public List<Dictionary<string,string>> Students {get;private set;}=[];
    public List<Dictionary<string,string>> Assessments {get;private set;}=[];
    public List<Dictionary<string,string>> Alerts {get;private set;}=[];
    public List<Dictionary<string,string>> Reflections {get;private set;}=[];
    public IEnumerable<IGrouping<string,Dictionary<string,string>>> PerformanceGroups => Grades.GroupBy(g=>g["StudentId"]+":"+g["SectionId"])
        .Where(g=>g.Any(IsLow) || Math.Abs(TrendChange(g) ?? 0)>=0.1);
    public record GradeChart(string Label,double Average,int Count);
    public IEnumerable<GradeChart> GradeCharts => Grades.GroupBy(g=>g["SectionId"]).Select(g=>new GradeChart($"{g.First()["Course"]} · {g.First()["SectionCode"]} · {g.First()["Semester"]} {g.First()["Year"]}",g.Average(Percent),g.Count()));
    public static double GroupAverage(IEnumerable<Dictionary<string,string>> grades)=>grades.Average(Percent);
    private static double Percent(Dictionary<string,string> g) => double.Parse(g["Percentage"],System.Globalization.CultureInfo.InvariantCulture);
    public static bool IsLow(Dictionary<string,string> g) => Percent(g)<60;
    // يقارن التقييمات المتجانسة زمنيًا؛ غياب بيانات كافية يعني أن الاتجاه غير قابل للحساب.
    public static double? TrendChange(IEnumerable<Dictionary<string,string>> grades) {
        var comparisons=grades.GroupBy(g=>g["Type"]).Select(group=>group.GroupBy(g=>g["Date"]).OrderBy(g=>g.Key).ToList()).Where(days=>days.Count>=2)
            .Select(days=>days.Last().Average(Percent)-days.First().Average(Percent)).ToList();
        return comparisons.Count==0 ? null : comparisons.Average();
    }
    // يحوّل نتيجة المقارنة الرقمية إلى وصف للعرض، ولا يغيّر الدرجات المخزنة.
    public static string Trend(IEnumerable<Dictionary<string,string>> grades) {
        var change=TrendChange(grades);
        if(change is null)return "بيانات غير كافية لمقارنة تقييمات من النوع نفسه";
        var delta=change.Value;
        return Math.Abs(delta)<0.1?"مستقر":$"{(delta>0?"تحسن":"تراجع")} بمقدار {Math.Abs(delta):0.#} نقطة مئوية";
    }
    public int UsersCount {get;private set;}
    public int DepartmentsCount {get;private set;}
    public int Unread => Alerts.Count(r=>r["IsRead"]=="0");
    public string? Message {get;private set;}
    public string? Error {get;private set;}
    private string Uid=>User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    // Every academic query applies the same student/section access scope.
    private const string Scope = """
    (@role='admin' OR (@role='student' AND e.StudentId=@user)
      OR (@role='instructor' AND s.InstructorId=@user)
      OR (@role='advisor' AND EXISTS(SELECT 1 FROM dbo.AdvisorAssignments aa WHERE aa.StudentId=e.StudentId AND aa.AdvisorId=@user)))
    """;
    // يربط معرف المستخدم ودوره كمعاملات لتطبيق نطاق البيانات المسموح به في استعلامات اللوحة.
    private List<Dictionary<string,string>> Read(string sql) {
        using var c=database.OpenConnection();using var q=c.CreateCommand();q.CommandText=sql;
        q.Parameters.AddWithValue("@role",Role);q.Parameters.AddWithValue("@user",Uid);
        using var r=q.ExecuteReader();var result=new List<Dictionary<string,string>>();
        while(r.Read()){var row=new Dictionary<string,string>();for(int i=0;i<r.FieldCount;i++)row[r.GetName(i)]=r.IsDBNull(i)?"":Convert.ToString(r.GetValue(i),System.Globalization.CultureInfo.InvariantCulture)!;result.Add(row);}return result;
    }
    // يحمّل أقسام اللوحة بحسب الدور؛ المتوسط المعروض هنا متوسط نسب الدرجات المتاحة.
    public void OnGet(){
        Courses=Read("""
        SELECT DISTINCT s.Id,c.Name,c.Code,c.CreditHours,s.SectionCode,s.Semester,s.Year,u.FullName AS Instructor,d.Name AS Department
        FROM dbo.CourseSections s JOIN dbo.Courses c ON c.Id=s.CourseId JOIN dbo.Users u ON u.Id=s.InstructorId
        LEFT JOIN dbo.Departments d ON d.Id=c.DepartmentId LEFT JOIN dbo.Enrollments e ON e.SectionId=s.Id
        WHERE
        """+Scope+" ORDER BY s.Year DESC,c.Code,s.SectionCode");
        Students=Read("""
        SELECT DISTINCT u.Id,e.Id AS EnrollmentId,u.FullName,u.Email,st.UniversityId,st.Level,st.Gpa,d.Name AS Department,c.Name AS Course,s.SectionCode,s.Semester,s.Year,e.Status
        FROM dbo.Enrollments e JOIN dbo.CourseSections s ON s.Id=e.SectionId JOIN dbo.Courses c ON c.Id=s.CourseId
        JOIN dbo.Students st ON st.Id=e.StudentId JOIN dbo.Users u ON u.Id=st.Id LEFT JOIN dbo.Departments d ON d.Id=u.DepartmentId WHERE
        """+Scope+""" ORDER BY u.FullName""");
        Grades=Read("""
        SELECT g.Id,g.StudentId,s.Id AS SectionId,u.FullName,st.UniversityId,c.Name AS Course,s.SectionCode,s.Semester,s.Year,a.Title,a.Type,a.Date,a.MaxScore,a.WeightPercentage,g.Score,g.EnteredAt,
        ROUND(g.Score*100.0/a.MaxScore,1) AS Percentage
        FROM dbo.Grades g JOIN dbo.Assessments a ON a.Id=g.AssessmentId JOIN dbo.CourseSections s ON s.Id=a.SectionId
        JOIN dbo.Courses c ON c.Id=s.CourseId JOIN dbo.Enrollments e ON e.SectionId=s.Id AND e.StudentId=g.StudentId
        JOIN dbo.Users u ON u.Id=g.StudentId JOIN dbo.Students st ON st.Id=u.Id WHERE
        """+Scope+" ORDER BY a.Date DESC,g.Id DESC");
        Assessments=Read("""
        SELECT DISTINCT a.Id,a.Title,a.Type,a.Date,a.MaxScore,a.WeightPercentage,c.Name AS Course,s.SectionCode,
        (SELECT COUNT(*) FROM dbo.Enrollments en WHERE en.SectionId=s.Id AND en.Status='active') AS StudentCount,
        (SELECT COUNT(*) FROM dbo.Enrollments en WHERE en.SectionId=s.Id AND en.Status='active'
          AND NOT EXISTS(SELECT 1 FROM dbo.Grades gr WHERE gr.AssessmentId=a.Id AND gr.StudentId=en.StudentId)) AS Remaining
        FROM dbo.Assessments a JOIN dbo.CourseSections s ON s.Id=a.SectionId JOIN dbo.Courses c ON c.Id=s.CourseId
        LEFT JOIN dbo.Enrollments e ON e.SectionId=s.Id WHERE
        """+Scope+" ORDER BY a.Date DESC,a.Id DESC");
        Reflections=Read("""
        SELECT r.Id,u.FullName,c.Name AS Course,a.Title,r.PerformanceLevel,r.ReasonText,r.CreatedAt
        FROM dbo.StudentReflections r JOIN dbo.Assessments a ON a.Id=r.AssessmentId JOIN dbo.CourseSections s ON s.Id=a.SectionId
        JOIN dbo.Courses c ON c.Id=s.CourseId JOIN dbo.Users u ON u.Id=r.StudentId JOIN dbo.Enrollments e ON e.StudentId=r.StudentId AND e.SectionId=s.Id WHERE
        """+Scope+" ORDER BY r.CreatedAt DESC");
        Alerts=Read("SELECT n.Id,n.Title,n.Body,n.Type,n.IsRead,n.CreatedAt,r.ReflectionId FROM dbo.Notifications n LEFT JOIN dbo.ReflectionReplyNotifications r ON r.NotificationId=n.Id WHERE n.UserId=@user ORDER BY n.CreatedAt DESC,n.Id DESC");
        if(Role=="admin"){UsersCount=int.Parse(Read("SELECT COUNT(*) AS N FROM dbo.Users")[0]["N"]);DepartmentsCount=int.Parse(Read("SELECT COUNT(*) AS N FROM dbo.Departments")[0]["N"]);}
    }
    public double? Average => Grades.Count==0?null:Grades.Average(g=>double.Parse(g["Percentage"],System.Globalization.CultureInfo.InvariantCulture));
    // يعلّم إشعار المستخدم الحالي فقط كمقروء حتى لو أُرسل معرف إشعار يخص مستخدمًا آخر.
    public IActionResult OnPostRead(int notificationId){
        using var c=database.OpenConnection();using var q=c.CreateCommand();
        q.CommandText="UPDATE dbo.Notifications SET IsRead=1 WHERE Id=@id AND UserId=@user";q.Parameters.AddWithValue("@id",notificationId);q.Parameters.AddWithValue("@user",Uid);q.ExecuteNonQuery();
        return Redirect("/#alerts");
    }
    // يتحقق من ملكية الطالب للتقييم ثم يحفظ انعكاسه؛ إعادة التوجيه بعد الحفظ تمنع إعادة إرسال النموذج بالتحديث.
    public IActionResult OnPostReflect(int assessmentId,string? level,string? reason){
        if(Role!="student")return Forbid();
        OnGet();
        if(!Assessments.Any(a=>a["Id"]==assessmentId.ToString())|| !new[]{"excellent","good","weak"}.Contains(level) || string.IsNullOrWhiteSpace(reason)||reason.Length>2000){
            Error="اختر تقييمًا مسجلًا واكتب انعكاسًا بين 1 و2000 حرف وحدد مستوى الأداء.";return Page();
        }
        using var c=database.OpenConnection();using var q=c.CreateCommand();
        q.CommandText="""
        IF EXISTS(SELECT 1 FROM dbo.StudentReflections WHERE StudentId=@user AND AssessmentId=@assessment)
        UPDATE dbo.StudentReflections SET PerformanceLevel=@level,ReasonText=@reason,CreatedAt=CONVERT(varchar(19),SYSUTCDATETIME(),120)
        WHERE StudentId=@user AND AssessmentId=@assessment
        ELSE
        INSERT INTO dbo.StudentReflections(StudentId,AssessmentId,PerformanceLevel,ReasonText) VALUES(@user,@assessment,@level,@reason)
        """;
        q.Parameters.AddWithValue("@user",Uid);q.Parameters.AddWithValue("@assessment",assessmentId);q.Parameters.AddWithValue("@level",level!);q.Parameters.AddWithValue("@reason",reason.Trim());q.ExecuteNonQuery();
        return Redirect("/#reflections");
    }
    // يسمح للمدير بتغيير حالة التسجيل ضمن الخيارات المعتمدة ويسجل العملية في سجل التدقيق.
    public IActionResult OnPostEnrollment(int enrollmentId,string? status) {
        if(Role!="admin")return Forbid();
        if(status is not ("active" or "withdrawn" or "excused"))return BadRequest();
        using var c=database.OpenConnection();using var tx=c.BeginTransaction();using var q=c.CreateCommand();q.Transaction=tx;
        q.CommandText="UPDATE dbo.Enrollments SET Status=@status WHERE Id=@id";
        q.Parameters.AddWithValue("@status",status);q.Parameters.AddWithValue("@id",enrollmentId);
        if(q.ExecuteNonQuery()!=1)return NotFound();
        q.CommandText="INSERT INTO dbo.AdminAudit(ActorId,Action) VALUES(@actor,@action)";q.Parameters.Clear();
        q.Parameters.AddWithValue("@actor",Uid);q.Parameters.AddWithValue("@action",$"Enrollment {enrollmentId}: {status}");q.ExecuteNonQuery();tx.Commit();
        return Redirect("/#students");
    }
    public static string Status(string s)=>s switch{"active"=>"منتظم","withdrawn"=>"منسحب","excused"=>"معتذر","completed"=>"مكتمل (سجل سابق)",_=>s};
    public static string Level(string s)=>s switch{"excellent"=>"ممتاز","good"=>"جيد","weak"=>"يحتاج تحسن",_=>s};
}
