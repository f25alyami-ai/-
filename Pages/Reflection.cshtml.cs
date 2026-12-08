// تفاصيل انعكاس الطالب ومناقشة الحلول والخطة وسجل التقدم.
// الطالب صاحب الانعكاس ومدرس شعبته يستطيعان الرد وإضافة الخطوات؛ المدير والمرشد المخول يقرآن فقط.
// تسجيل إنجاز خطوة مسموح لصاحبها الطالب، مع الاحتفاظ بتاريخ التسجيلات السابقة.
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;
namespace SmartFollowUp.Pages;

public class ReflectionModel(AcademicDatabase database):PageModel
{
    public string StudentName {get;private set;}="";
    public string Course {get;private set;}="";
    public string Title {get;private set;}="";
    public string Reason {get;private set;}="";
    public string Level {get;private set;}="";
    public string Date {get;private set;}="";
    public int SectionId {get;private set;}
    public bool CanReply=>User.IsInRole("instructor") || User.IsInRole("student");
    private string Uid=>User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private int studentId, instructorId;
    [BindProperty] public string? Body {get;set;}
    [TempData] public string? Notice {get;set;}
    public record Reply(string Name,string Body,string Date,bool IsTeacher);
    public List<Reply> Replies {get;}=[];
    public record Step(int Id,string Title,string Period,string DueDate,string Creator,bool Done,bool Recorded);
    public record Progress(string StepTitle,bool Done,string Note,string Date);
    public List<Step> Steps {get;}=[];
    public List<Progress> ProgressHistory {get;}=[];
    public static string PeriodLabel(string period)=>period switch{"daily"=>"يومية","weekly"=>"أسبوعية",_=>"شهرية"};
    // يفحص علاقة المستخدم بالانعكاس قبل قراءة تفاصيله؛ إخفاء روابط الواجهة ليس بديلًا لهذا الفحص.
    private bool Load(int id){
        using var c=database.OpenConnection();using var q=c.CreateCommand();
        q.CommandText="""
            SELECT r.StudentId,s.InstructorId,u.FullName,c.Name,a.Title,r.ReasonText,r.PerformanceLevel,r.CreatedAt
            FROM dbo.StudentReflections r JOIN dbo.Users u ON u.Id=r.StudentId JOIN dbo.Assessments a ON a.Id=r.AssessmentId
            JOIN dbo.CourseSections s ON s.Id=a.SectionId JOIN dbo.Courses c ON c.Id=s.CourseId
            WHERE r.Id=@id AND (@role='admin' OR (@role='advisor' AND EXISTS(SELECT 1 FROM dbo.AdvisorAssignments aa WHERE aa.StudentId=r.StudentId AND aa.AdvisorId=@user)) OR (@role='student' AND r.StudentId=@user) OR (@role='instructor' AND s.InstructorId=@user))
            """;
        q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@role",User.FindFirstValue(ClaimTypes.Role)!);q.Parameters.AddWithValue("@user",Uid);
        using(var r=q.ExecuteReader()){if(!r.Read())return false;studentId=r.GetInt32(0);instructorId=r.GetInt32(1);StudentName=r.GetString(2);Course=r.GetString(3);Title=r.GetString(4);Reason=r.GetString(5);Level=IndexModel.Level(r.GetString(6));Date=r.GetString(7);}
        q.CommandText="SELECT a.SectionId FROM dbo.StudentReflections r JOIN dbo.Assessments a ON a.Id=r.AssessmentId WHERE r.Id=@id";
        SectionId=Convert.ToInt32(q.ExecuteScalar());
        q.CommandText="SELECT u.FullName,r.Body,r.CreatedAt,u.Role FROM dbo.ReflectionReplies r JOIN dbo.Users u ON u.Id=r.SenderId WHERE r.ReflectionId=@id ORDER BY r.Id";
        using(var rows=q.ExecuteReader())while(rows.Read())Replies.Add(new(rows.GetString(0),rows.GetString(1),rows.GetString(2),rows.GetString(3)=="instructor"));
        q.CommandText="SELECT st.Id,st.Title,st.Period,st.DueDate,u.FullName,(SELECT TOP 1 p.Done FROM dbo.ImprovementProgress p WHERE p.StepId=st.Id ORDER BY p.Id DESC) FROM dbo.ImprovementSteps st JOIN dbo.Users u ON u.Id=st.CreatedBy WHERE st.ReflectionId=@id ORDER BY st.DueDate,st.Id";
        using(var rows=q.ExecuteReader())while(rows.Read())Steps.Add(new(rows.GetInt32(0),rows.GetString(1),rows.GetString(2),rows.GetString(3),rows.GetString(4),!rows.IsDBNull(5)&&rows.GetInt32(5)==1,!rows.IsDBNull(5)));
        q.CommandText="SELECT st.Title,p.Done,p.Note,p.CreatedAt FROM dbo.ImprovementProgress p JOIN dbo.ImprovementSteps st ON st.Id=p.StepId WHERE st.ReflectionId=@id ORDER BY p.Id DESC";
        using(var rows=q.ExecuteReader())while(rows.Read())ProgressHistory.Add(new(rows.GetString(0),rows.GetInt32(1)==1,rows.GetString(2),rows.GetString(3)));
        return true;
    }
    public IActionResult OnGet(int id)=>Load(id)?Page():NotFound();
    // يحفظ رد الطالب أو المدرس وإشعار الطرف الآخر معًا في معاملة واحدة بعد إعادة التحقق من العلاقة.
    public IActionResult OnPost(int id){
        if(!CanReply)return StatusCode(403);
        if(!Load(id))return NotFound();
        if(string.IsNullOrWhiteSpace(Body)||Body.Length>4000)ModelState.AddModelError("Body","اكتب الرد أو الحلول المقترحة بما لا يتجاوز 4000 حرف.");
        if(!ModelState.IsValid)return Page();
        using var c=database.OpenConnection();using var tx=c.BeginTransaction();using var q=c.CreateCommand();q.Transaction=tx;
        // Recheck ownership inside the write transaction before creating a message or notification.
        q.CommandText="SELECT 1 FROM dbo.StudentReflections r JOIN dbo.Assessments a ON a.Id=r.AssessmentId JOIN dbo.CourseSections s ON s.Id=a.SectionId WHERE r.Id=@id AND ((@role='student' AND r.StudentId=@user) OR (@role='instructor' AND s.InstructorId=@user))";
        q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@role",User.FindFirstValue(ClaimTypes.Role)!);q.Parameters.AddWithValue("@user",Uid);
        if(q.ExecuteScalar() is null)return NotFound();
        q.CommandText="INSERT INTO dbo.ReflectionReplies(ReflectionId,SenderId,Body) VALUES(@id,@user,@body)";q.Parameters.AddWithValue("@body",Body!.Trim());q.ExecuteNonQuery();
        // SCOPE_IDENTITY يعيد معرف الإشعار الجديد في الدفعة نفسها بدل RETURNING المتاح في SQLite فقط.
        q.CommandText="INSERT INTO dbo.Notifications(UserId,Title,Body,Type) VALUES(@recipient,@title,@notice,'update'); SELECT CAST(SCOPE_IDENTITY() AS INT)";
        q.Parameters.AddWithValue("@recipient",User.IsInRole("instructor")?studentId:instructorId);
        q.Parameters.AddWithValue("@title","رد جديد على الانعكاس الأكاديمي");q.Parameters.AddWithValue("@notice",$"أرسل {User.Identity?.Name} ردًا بخصوص {Title} في {Course}. افتح المحادثة للاطلاع على التفاصيل.");
        var notificationId=Convert.ToInt64(q.ExecuteScalar());
        q.CommandText="INSERT INTO dbo.ReflectionReplyNotifications(NotificationId,ReflectionId) VALUES(@notification,@id)";q.Parameters.AddWithValue("@notification",notificationId);q.ExecuteNonQuery();
        tx.Commit();Notice="تم إرسال الرد وإشعار الطرف الآخر داخل المنصة.";return RedirectToPage(new{id});
    }
    // يضيف خطوة يومية أو أسبوعية أو شهرية مع التحقق من صاحب الانعكاس والمدرس المرتبط به.
    public IActionResult OnPostStep(int id,string? stepTitle,string? period,DateOnly? dueDate){
        if(!CanReply)return StatusCode(403);
        if(!Load(id))return NotFound();
        if(string.IsNullOrWhiteSpace(stepTitle)||stepTitle.Length>500||period is not ("daily" or "weekly" or "monthly")||dueDate is null){Notice="أدخل خطوة لا تتجاوز 500 حرف ونوع الخطة وتاريخها.";return RedirectToPage(new{id});}
        using var c=database.OpenConnection();using var q=c.CreateCommand();
        q.CommandText="""
            INSERT INTO dbo.ImprovementSteps(ReflectionId,CreatedBy,Title,Period,DueDate)
            SELECT r.Id,@user,@title,@period,@date FROM dbo.StudentReflections r JOIN dbo.Assessments a ON a.Id=r.AssessmentId JOIN dbo.CourseSections s ON s.Id=a.SectionId
            WHERE r.Id=@id AND ((@role='student' AND r.StudentId=@user) OR (@role='instructor' AND s.InstructorId=@user))
            """;
        q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@user",Uid);q.Parameters.AddWithValue("@role",User.FindFirstValue(ClaimTypes.Role)!);
        q.Parameters.AddWithValue("@title",stepTitle.Trim());q.Parameters.AddWithValue("@period",period);q.Parameters.AddWithValue("@date",dueDate.Value.ToString("yyyy-MM-dd"));
        if(q.ExecuteNonQuery()!=1)return NotFound();Notice="تمت إضافة خطوة التحسين.";return RedirectToPage(new{id});
    }
    // يسجل إفادة الطالب عن الإنجاز كسجل جديد؛ يحتفظ بتاريخ المتابعة بدل استبدال السجلات السابقة.
    public IActionResult OnPostProgress(int id,int stepId,int done,string? note){
        if(!User.IsInRole("student"))return StatusCode(403);
        if(!ModelState.IsValid || done is not (0 or 1)||(note?.Length??0)>2000)return BadRequest();
        using var c=database.OpenConnection();using var q=c.CreateCommand();
        q.CommandText="""
            INSERT INTO dbo.ImprovementProgress(StepId,StudentId,Done,Note)
            SELECT st.Id,@user,@done,@note FROM dbo.ImprovementSteps st JOIN dbo.StudentReflections r ON r.Id=st.ReflectionId
            WHERE st.Id=@step AND r.Id=@id AND r.StudentId=@user
            """;
        q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@step",stepId);q.Parameters.AddWithValue("@user",Uid);q.Parameters.AddWithValue("@done",done);q.Parameters.AddWithValue("@note",note?.Trim()??"");
        if(q.ExecuteNonQuery()!=1)return NotFound();Notice="تم تسجيل تقدمك والاحتفاظ به في سجل المتابعة.";return RedirectToPage(new{id});
    }
}
