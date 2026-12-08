// تسجيل الدخول بالمعرّف الجامعي أو البريد وكلمة المرور.
// ينظف المعرّف من محارف التنسيق ويحوّل الأرقام العربية والفارسية قبل البحث.
// يتحقق من تجزئة كلمة المرور ثم ينشئ جلسة Cookie تحتوي معرّف المستخدم واسمه ودوره.
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SmartFollowUp.Data;

namespace SmartFollowUp.Pages;

public class LoginModel(AcademicDatabase database) : PageModel
{
    [BindProperty, Required(ErrorMessage = "أدخل المعرّف الجامعي أو البريد الإلكتروني.")]
    public string Identifier { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "أدخل كلمة المرور.")]
    public string Password { get; set; } = "";
    public IActionResult OnGet() => User.Identity?.IsAuthenticated == true ? RedirectToPage("/Index") : Page();
    // ينظف المعرف، ويتحقق من تجزئة كلمة المرور، ثم ينشئ جلسة؛ إعادة التوجيه مقيدة بعنوان محلي لمنع التحويل لموقع خارجي.
    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (!ModelState.IsValid) return Page();
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        // مقارنة البريد غير حساسة لحالة الأحرف بفضل ترتيب القاعدة Arabic_CI_AS بدل COLLATE NOCASE السابق.
        command.CommandText = "SELECT Id,FullName,Role,PasswordHash FROM dbo.Users WHERE Email=@identifier OR UniversityIdentifier=@identifier";
        var normalized = string.Concat(Identifier.Trim().Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.Format)
            .Select(ch => ch >= '٠' && ch <= '٩' ? (char)('0' + ch - '٠') : ch >= '۰' && ch <= '۹' ? (char)('0' + ch - '۰') : ch));
        command.Parameters.AddWithValue("@identifier", normalized);
        int id = 0; string? name = null, role = null, hash = null;
        using (var reader = command.ExecuteReader())
        {
            if (reader.Read()) { id = reader.GetInt32(0); name = reader.GetString(1); role = reader.GetString(2); hash = reader.GetString(3); }
        }
        if (hash is null || new PasswordHasher<string>().VerifyHashedPassword(name!, hash, Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError("", "المعرّف أو كلمة المرور غير صحيحة.");
            return Page();
        }
        var identity = new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Name, name!), new Claim(ClaimTypes.Role, role!)
        }, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
        command.CommandText = "UPDATE dbo.Users SET LastLogin=CONVERT(varchar(19),SYSUTCDATETIME(),120) WHERE Id=@id";
        command.Parameters.Clear(); command.Parameters.AddWithValue("@id", id); command.ExecuteNonQuery();
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}
