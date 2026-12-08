// ينهي جلسة المستخدم عبر تسجيل الخروج من مصادقة Cookies.
// استخدام POST مع حماية Razor Pages يمنع تنفيذ الخروج عبر رابط GET عادي.
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace SmartFollowUp.Pages;
public class LogoutModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Index");
    // ينهي جلسة الدخول بطلب إرسال محمي بدل تسجيل الخروج لمجرد فتح رابط.
    public async Task<IActionResult> OnPostAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Login");
    }
}
