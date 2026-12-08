using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;

namespace SmartFollowUp.Pages;

// المدير والمدرس لا يملكان مسار عرض هنا. التفويض يُعاد من القاعدة عند كل قراءة وإرسال.
[Authorize(Roles = "student,advisor")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(32768)]
public class InquiriesModel(AcademicDatabase database, IDataProtectionProvider protection) : PageModel
{
    public record Contact(int StudentId, int AdvisorId, string Name);
    public record Message(bool Mine, string Text, string Date);
    public List<Contact> Contacts { get; } = [];
    public List<Message> Messages { get; } = [];
    public Contact? Selected { get; private set; }
    [BindProperty(SupportsGet = true)] public int StudentId { get; set; }
    [BindProperty(SupportsGet = true)] public int AdvisorId { get; set; }
    [BindProperty, Required(ErrorMessage = "اكتب رسالتك."), StringLength(4000, ErrorMessage = "الحد الأقصى 4000 حرف.")]
    public string Body { get; set; } = "";
    private string Uid => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    // ربط غرض التشفير بالمحادثة يمنع نقل نص مشفر من محادثة أخرى وفكّه هنا.
    private IDataProtector Cipher => protection.CreateProtector("SmartFollowUp.Inquiries.v1", StudentId.ToString(), AdvisorId.ToString());
    private const string Allowed = """
        SELECT a.StudentId,a.AdvisorId,CASE WHEN @role='student' THEN mentor.FullName ELSE student.FullName END
        FROM dbo.AdvisorAssignments a JOIN dbo.Students s ON s.Id=a.StudentId
        JOIN dbo.Users student ON student.Id=s.Id JOIN dbo.Users mentor ON mentor.Id=a.AdvisorId
        WHERE student.Role='student' AND mentor.Role='advisor'
        AND ((@role='student' AND s.Id=@uid) OR (@role='advisor' AND a.AdvisorId=@uid))
        """;

    private bool Load()
    {
        using var c = database.OpenConnection();
        using var q = c.CreateCommand();
        q.CommandText = Allowed;
        q.Parameters.AddWithValue("@uid", Uid);
        q.Parameters.AddWithValue("@role", User.FindFirstValue(ClaimTypes.Role)!);
        using (var r = q.ExecuteReader())
            while (r.Read()) Contacts.Add(new(r.GetInt32(0), r.GetInt32(1), r.GetString(2)));
        if (StudentId == 0 && AdvisorId == 0 && Contacts.Count > 0)
        { StudentId = Contacts[0].StudentId; AdvisorId = Contacts[0].AdvisorId; }
        Selected = Contacts.FirstOrDefault(x => x.StudentId == StudentId && x.AdvisorId == AdvisorId);
        if (Selected is null) return StudentId == 0 && AdvisorId == 0;
        // TOP 100 بدل LIMIT؛ آخر رسائل المحادثة ثم تُعكس للعرض تصاعديًا.
        q.CommandText = "SELECT TOP 100 SenderId,Ciphertext,CreatedAt FROM dbo.InquiryMessages WHERE StudentId=@student AND AdvisorId=@advisor ORDER BY Id DESC";
        q.Parameters.Clear();
        q.Parameters.AddWithValue("@student", StudentId); q.Parameters.AddWithValue("@advisor", AdvisorId);
        using var rows = q.ExecuteReader();
        while (rows.Read())
        {
            string text;
            try { text = Cipher.Unprotect(rows.GetString(1)); }
            catch (CryptographicException) { text = "تعذر فك هذه الرسالة. يلزم استعادة مفاتيح التشفير الأصلية."; }
            Messages.Add(new(rows.GetInt32(0).ToString() == Uid, text, rows.GetString(2)));
        }
        Messages.Reverse();
        return true;
    }

    public IActionResult OnGet() => Load() ? Page() : NotFound();

    public IActionResult OnPost()
    {
        if (!Load() || Selected is null) return NotFound();
        if (string.IsNullOrWhiteSpace(Body)) ModelState.AddModelError(nameof(Body), "اكتب رسالة غير فارغة.");
        if (!ModelState.IsValid) return Page();
        using var c = database.OpenConnection();
        using var tx = c.BeginTransaction();
        using var q = c.CreateCommand(); q.Transaction = tx;
        // إعادة فحص التكليف داخل معاملة الحفظ لمنع إرسال الرسالة بعد سحب صلاحية المرشد؛ الاستعلام الفرعي يحتاج اسمًا مستعارًا في SQL Server.
        q.CommandText = "SELECT COUNT(*) FROM (" + Allowed + ") AS scope WHERE StudentId=@student AND AdvisorId=@advisor";
        q.Parameters.AddWithValue("@uid", Uid); q.Parameters.AddWithValue("@role", User.FindFirstValue(ClaimTypes.Role)!);
        q.Parameters.AddWithValue("@student", StudentId); q.Parameters.AddWithValue("@advisor", AdvisorId);
        if (Convert.ToInt32(q.ExecuteScalar()) != 1) return NotFound();
        // مقارنة نصية بنفس صيغة التخزين 'yyyy-MM-dd HH:mm:ss' تعادل datetime('now','-1 minute') السابقة.
        q.CommandText = "SELECT COUNT(*) FROM dbo.InquiryMessages WHERE SenderId=@uid AND CreatedAt>=CONVERT(varchar(19),DATEADD(minute,-1,SYSUTCDATETIME()),120)";
        if (Convert.ToInt32(q.ExecuteScalar()) >= 20) return StatusCode(429);
        q.CommandText = "INSERT INTO dbo.InquiryMessages(StudentId,AdvisorId,SenderId,Ciphertext) VALUES(@student,@advisor,@uid,@body)";
        q.Parameters.AddWithValue("@body", Cipher.Protect(Body.Trim())); q.ExecuteNonQuery();
        tx.Commit();
        return RedirectToPage(new { StudentId, AdvisorId });
    }
}
