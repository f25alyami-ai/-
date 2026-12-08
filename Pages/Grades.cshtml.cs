// رصد الدرجات لمدير النظام فقط، مع إظهار الطلاب المنتظمين في الشعبة.
// Scores قاموس مفتاحه رقم الطالب وقيمته الدرجة؛ القيم الفارغة لا تُحفظ كصفر.
// التحقق من الطلاب والحدود يسبق الحفظ الجماعي داخل معاملة واحدة.
// الدرجات FLOAT في SQL Server؛ القراءة عبر GetDouble ثم تحويل إلى decimal للنموذج.
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;
namespace SmartFollowUp.Pages;

[Microsoft.AspNetCore.Authorization.Authorize(Roles="admin")]
public class GradesModel(AcademicDatabase database) : PageModel
{
    public string Title {get;private set;}="";
    public int SectionId {get;private set;}
    public decimal Maximum {get;private set;}
    public List<StudentRow> Students {get;}=[];
    public record StudentRow(int Id,string Name,string UniversityId,decimal? Score);
    [BindProperty] public Dictionary<int,decimal?> Scores {get;set;}=[];
    [TempData] public string? Success {get;set;}
    // يحمّل التقييم وقائمة الطلاب المنتظمين بعد التحقق من صلاحية المدير.
    private bool Load(int id)
    {
        if(!User.IsInRole("admin")) return false;
        using var c=database.OpenConnection(); using var q=c.CreateCommand();
        q.CommandText="SELECT a.Title,a.SectionId,a.MaxScore FROM dbo.Assessments a JOIN dbo.CourseSections s ON s.Id=a.SectionId WHERE a.Id=@id";
        q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@user",User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        using(var r=q.ExecuteReader()) { if(!r.Read())return false;Title=r.GetString(0);SectionId=r.GetInt32(1);Maximum=Convert.ToDecimal(r.GetDouble(2)); }
        q.CommandText="SELECT u.Id,u.FullName,s.UniversityId,g.Score FROM dbo.Enrollments e JOIN dbo.Students s ON s.Id=e.StudentId JOIN dbo.Users u ON u.Id=s.Id LEFT JOIN dbo.Grades g ON g.StudentId=s.Id AND g.AssessmentId=@id WHERE e.SectionId=@section AND e.Status='active' ORDER BY s.UniversityId";
        q.Parameters.AddWithValue("@section",SectionId);
        using var rows=q.ExecuteReader();while(rows.Read()) Students.Add(new(rows.GetInt32(0),rows.GetString(1),rows.GetString(2),rows.IsDBNull(3)?null:Convert.ToDecimal(rows.GetDouble(3))));return true;
    }
    public IActionResult OnGet(int id) { if(!Load(id))return NotFound();Scores=Students.ToDictionary(s=>s.Id,s=>s.Score);return Page(); }
    // يرفض معرفات خارج قائمة الطلاب والدرجات خارج النطاق؛ الحقول الفارغة لا تحذف درجات سبق رصدها.
    public IActionResult OnPost(int id)
    {
        if(!Load(id))return NotFound();
        if(Scores.Keys.Any(key=>!Students.Any(s=>s.Id==key)))return BadRequest();
        foreach(var score in Scores) if(score.Value is not null && (score.Value<0 || score.Value>Maximum)) ModelState.AddModelError($"Scores[{score.Key}]",$"الدرجة يجب أن تكون بين صفر و{Maximum}.");
        if(!ModelState.IsValid){foreach(var student in Students)Scores.TryAdd(student.Id,student.Score);return Page();}
        using var c=database.OpenConnection();using var tx=c.BeginTransaction();
        foreach(var score in Scores.Where(s=>s.Value.HasValue))
        {
            using var q=c.CreateCommand();q.Transaction=tx;
            // التحديث أو الإدراج حسب وجود الدرجة سابقًا؛ مشغلات التحقق تعمل على المسارين.
            q.CommandText="""
            IF EXISTS(SELECT 1 FROM dbo.Grades WHERE AssessmentId=@assessment AND StudentId=@student)
            UPDATE dbo.Grades SET Score=@score,EnteredBy=@user,EnteredAt=CONVERT(varchar(19),SYSUTCDATETIME(),120)
            WHERE AssessmentId=@assessment AND StudentId=@student
            ELSE
            INSERT INTO dbo.Grades(AssessmentId,StudentId,Score,EnteredBy) VALUES(@assessment,@student,@score,@user)
            """;
            q.Parameters.AddWithValue("@assessment",id);q.Parameters.AddWithValue("@student",score.Key);q.Parameters.AddWithValue("@score",score.Value!.Value);q.Parameters.AddWithValue("@user",User.FindFirstValue(ClaimTypes.NameIdentifier)!);q.ExecuteNonQuery();
        }
        tx.Commit();Success="تم حفظ الدرجات بنجاح.";return RedirectToPage(new{id});
    }
}
