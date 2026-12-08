// نقطة تشغيل الموقع: تجهيز الخدمات، تهيئة قاعدة بيانات SQL Server، ثم استقبال طلبات الصفحات.
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Claims;
var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
// حفظ مفاتيح حماية الجلسات يسمح بقراءة ملفات الارتباط بعد إعادة التشغيل؛ لا تنشر مجلد المفاتيح.
var dataProtection = builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")));
// حماية المفاتيح الجديدة بحساب Windows؛ احتفظ بنسخة آمنة ولا تنقلها إلى GitHub.
if (OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options => {
    options.LoginPath = "/Login";
    options.Cookie.Name = "SmartFollowUp.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    // إعادة فحص الدور والاسم من القاعدة تُبطل الجلسة القديمة إذا تغيرت بيانات صاحبها؛ المعرّف رقمي والقيم غير الصالحة تُرفض فورًا.
    options.Events.OnValidatePrincipal = context => {
        if (!long.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) { context.RejectPrincipal(); return Task.CompletedTask; }
        using var connection = context.HttpContext.RequestServices.GetRequiredService<SmartFollowUp.Data.AcademicDatabase>().OpenConnection();
        using var query = connection.CreateCommand();
        query.CommandText = "SELECT Role,FullName FROM dbo.Users WHERE Id=@id";
        query.Parameters.AddWithValue("@id", userId);
        using var row = query.ExecuteReader();
        if(!row.Read() || row.GetString(0) != context.Principal?.FindFirstValue(ClaimTypes.Role) || row.GetString(1) != context.Principal?.Identity?.Name) context.RejectPrincipal();
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
// الأصل أن كل الصفحات تتطلب الدخول، والاستثناء الصريح هو صفحة تسجيل الدخول فقط.
builder.Services.AddRazorPages(options => {
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/Login");
});
builder.Services.AddSingleton<SmartFollowUp.Data.AcademicDatabase>();
builder.Services.AddSingleton<SmartFollowUp.Data.GroqAssistant>();
var app = builder.Build();
app.Services.GetRequiredService<SmartFollowUp.Data.AcademicDatabase>().Initialize();
// وضع تعبئة البيانات التجريبية ينتهي بعد تنفيذ الإضافة ولا يشغّل خادم الموقع؛ يشمل سيناريوهات الدرجات والمحادثات الـ300.
if(args.Contains("--seed-demo"))
{
    SmartFollowUp.Data.DemoSeeder.Run(app.Services.GetRequiredService<SmartFollowUp.Data.AcademicDatabase>());
    SmartFollowUp.Data.DemoConversationsSeeder.Run(app.Services.GetRequiredService<SmartFollowUp.Data.AcademicDatabase>());
    return;
}
// وضع النقل ينسخ كل الصفوف من قاعدة SQLite القديمة إلى SQL Server بمعرفاتها نفسها ثم ينتهي.
if(args.Contains("--migrate-sqlite"))
{
    SmartFollowUp.Data.SqliteToSqlServerMigrator.Run(app.Services.GetRequiredService<SmartFollowUp.Data.AcademicDatabase>());
    return;
}
app.UseStaticFiles();
// HTTP مقبول للتجربة على الجهاز نفسه فقط؛ لا نعرض المحادثات عبر اتصال شبكي غير مشفر.
app.Use(async (context, next) => {
    if (context.Request.Path.StartsWithSegments("/Inquiries")) {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!context.Request.IsHttps && (context.Connection.RemoteIpAddress is null || !System.Net.IPAddress.IsLoopback(context.Connection.RemoteIpAddress))) {
            context.Response.StatusCode = 400;
            await context.Response.WriteAsync("HTTPS is required for private inquiries.");
            return;
        }
    }
    await next();
});
// الترتيب مهم: تحديد هوية المستخدم أولًا، ثم التحقق من صلاحياته قبل تنفيذ الصفحة.
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.Run();
