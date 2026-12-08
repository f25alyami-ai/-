// يعرض تفاصيل شعبة محددة؛ id هنا رقم الشعبة وليس رقم المقرر العام.
// الطالب يرى درجته، والمدرس أو المدير يرى متوسط الدرجات في التقييم.
// إظهار زر الرصد في الواجهة لا يغني عن حماية صفحات الرصد نفسها.
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;

namespace SmartFollowUp.Pages;

public class CourseModel(AcademicDatabase database) : PageModel
{
    public string CourseName { get; private set; } = "";
    public string Code { get; private set; } = "";
    public string Section { get; private set; } = "";
    public string Instructor { get; private set; } = "";
    public string Semester { get; private set; } = "";
    public int CreditHours { get; private set; }
    public List<AssessmentRow> Assessments { get; } = [];
    public bool IsStudent => User.IsInRole("student");
    public bool CanAssess => User.IsInRole("admin");
    public bool CanGrade => User.IsInRole("admin");
    public double? Average => Assessments.Any(a => a.Score.HasValue)
        ? Assessments.Where(a => a.Score.HasValue).Sum(a => a.Score!.Value / a.MaxScore * a.Weight) / Assessments.Where(a => a.Score.HasValue).Sum(a => a.Weight) * 100 : null;
    public record AssessmentRow(string Title, string Type, string Date, double MaxScore, double Weight, double? Score, int Id);
    // يقيّد الوصول بحسب دور المستخدم وعلاقته بالشعبة؛ الطالب يرى درجاته، وبقية الأدوار المسموحة ترى الملخص.
    public IActionResult OnGet(int id)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT c.Name,c.Code,c.CreditHours,s.SectionCode,s.Semester,s.Year,u.FullName
            FROM dbo.CourseSections s JOIN dbo.Courses c ON c.Id=s.CourseId JOIN dbo.Users u ON u.Id=s.InstructorId
            WHERE s.Id=@id AND (
              @role='admin' OR (@role='instructor' AND s.InstructorId=@user) OR
              (@role='student' AND EXISTS(SELECT 1 FROM dbo.Enrollments e WHERE e.SectionId=s.Id AND e.StudentId=@user)))
            """;
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@user", User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        command.Parameters.AddWithValue("@role", User.FindFirstValue(ClaimTypes.Role)!);
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) return NotFound();
            CourseName = reader.GetString(0); Code = reader.GetString(1); CreditHours = reader.GetInt32(2);
            Section = reader.GetString(3); Semester = reader.GetString(4) + " " + reader.GetInt32(5); Instructor = reader.GetString(6);
        }
        command.CommandText = """
            SELECT a.Title,a.Type,a.Date,a.MaxScore,a.WeightPercentage,
              CASE WHEN @role='student' THEN (SELECT g.Score FROM dbo.Grades g WHERE g.AssessmentId=a.Id AND g.StudentId=@user)
              ELSE (SELECT AVG(g.Score) FROM dbo.Grades g WHERE g.AssessmentId=a.Id) END, a.Id
            FROM dbo.Assessments a WHERE a.SectionId=@id ORDER BY a.Date,a.Id
            """;
        using var rows = command.ExecuteReader();
        while(rows.Read()) Assessments.Add(new(rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetDouble(3), rows.GetDouble(4), rows.IsDBNull(5) ? null : rows.GetDouble(5), rows.GetInt32(6)));
        return Page();
    }
    public string TypeLabel(string type) => type switch { "quiz" => "اختبار قصير", "assignment" => "واجب", "midterm" => "منتصف الفصل", "final" => "اختبار نهائي", "project" => "مشروع", _ => type };
}
