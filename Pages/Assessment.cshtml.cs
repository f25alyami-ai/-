// إنشاء تقييم جديد لشعبة بواسطة مدير النظام فقط.
// MaxScore الدرجة القصوى للتقييم، وWeight نسبته من الدرجة النهائية؛ المفهومان مختلفان.
// يمنع تجاوز مجموع الأوزان 100% ثم يفتح صفحة رصد درجات التقييم الجديد.
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;
namespace SmartFollowUp.Pages;

[Microsoft.AspNetCore.Authorization.Authorize(Roles="admin")]
public class AssessmentModel(AcademicDatabase database) : PageModel
{
    [BindProperty, Required, StringLength(150)] public string Title { get; set; } = "";
    [BindProperty] public string Type { get; set; } = "quiz";
    [BindProperty] public DateOnly? Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    [BindProperty, Range(0.01,10000)] public decimal MaxScore { get; set; } = 20;
    [BindProperty, Range(0.01,100)] public decimal Weight { get; set; } = 10;
    public string CourseName { get; private set; } = "";
    // يتحقق من دور المدير ووجود الشعبة قبل السماح بعرض نموذج التقييم أو حفظه.
    private bool CanEdit(int id)
    {
        if (!User.IsInRole("admin")) return false;
        using var c = database.OpenConnection(); using var q = c.CreateCommand();
        q.CommandText = "SELECT c.Name FROM dbo.CourseSections s JOIN dbo.Courses c ON c.Id=s.CourseId WHERE s.Id=@id";
        q.Parameters.AddWithValue("@id",id); q.Parameters.AddWithValue("@user",User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        CourseName = q.ExecuteScalar() as string ?? ""; return CourseName.Length > 0;
    }
    public IActionResult OnGet(int id) => CanEdit(id) ? Page() : NotFound();
    // يتحقق من النوع والتاريخ والدرجة والوزن، ويرفض تجاوز مجموع أوزان الشعبة الحد المسموح قبل الإدراج.
    public IActionResult OnPost(int id)
    {
        if (!CanEdit(id)) return NotFound();
        if (!new[]{"quiz","midterm","final","assignment","project"}.Contains(Type)) ModelState.AddModelError("Type","اختر نوع تقييم صحيحًا.");
        if (Date is null) ModelState.AddModelError("Date","أدخل تاريخ التقييم.");
        if (!ModelState.IsValid) return Page();
        using var c = database.OpenConnection(); using var tx = c.BeginTransaction(); using var q = c.CreateCommand(); q.Transaction=tx;
        q.CommandText="SELECT COALESCE(SUM(WeightPercentage),0) FROM dbo.Assessments WHERE SectionId=@id"; q.Parameters.AddWithValue("@id",id);
        if(Convert.ToDecimal(q.ExecuteScalar()) + Weight > 100) { ModelState.AddModelError("Weight","مجموع أوزان التقييمات لا يمكن أن يتجاوز 100%."); return Page(); }
        // SCOPE_IDENTITY يعيد معرف التقييم الجديد في الدفعة نفسها بدل RETURNING المتاح في SQLite فقط.
        q.CommandText="INSERT INTO dbo.Assessments(SectionId,Type,Title,Date,MaxScore,WeightPercentage) VALUES(@id,@type,@title,@date,@max,@weight); SELECT CAST(SCOPE_IDENTITY() AS INT)";
        q.Parameters.AddWithValue("@type",Type); q.Parameters.AddWithValue("@title",Title.Trim()); q.Parameters.AddWithValue("@date",Date!.Value.ToString("yyyy-MM-dd")); q.Parameters.AddWithValue("@max",MaxScore); q.Parameters.AddWithValue("@weight",Weight);
        var assessmentId=Convert.ToInt32(q.ExecuteScalar()); tx.Commit(); return RedirectToPage("/Grades",new {id=assessmentId});
    }
}
