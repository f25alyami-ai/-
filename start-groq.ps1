# يشغّل الموقع محليًا مع مفتاح Groq للجلسة الحالية، دون حفظ المفتاح في ملف إعدادات.
# أوقف التنفيذ عند خطأ PowerShell بدل متابعة تشغيل ناقص الإعداد.
$ErrorActionPreference = 'Stop'
# انتقل لمجلد هذا الملف حتى يعمل التشغيل مهما كان المجلد المفتوح في الطرفية.
Set-Location -LiteralPath $PSScriptRoot
# الإدخال ظاهر بطلب المستخدم لتسهيل اللصق؛ تجنب مشاركة الشاشة أثناء إدخاله.
Write-Warning 'The API key will be visible on screen. Do not share screenshots of this prompt.'
$groqKeyText = (Read-Host 'Enter Groq API key (visible; not saved by this script)').Trim()
if ([string]::IsNullOrWhiteSpace($groqKeyText)) {
    throw 'Groq API key cannot be empty.'
}
# نحفظ القيمة السابقة لاستعادتها عند انتهاء الموقع أو مقاطعة التشغيل.
$previousGroqKey = [Environment]::GetEnvironmentVariable('GROQ_API_KEY','Process')
try {
    # يرث الموقع هذا المتغير من العملية الحالية؛ لا نغير إعدادات Windows الدائمة.
    $env:GROQ_API_KEY = $groqKeyText
    # يتطلب وجود حزم المشروع المستعادة مسبقًا؛ العنوان محلي على هذا الجهاز فقط.
    dotnet run --no-restore --project "$PSScriptRoot/SmartFollowUp.csproj" --urls http://127.0.0.1:5088
} finally {
    [Environment]::SetEnvironmentVariable('GROQ_API_KEY',$previousGroqKey,'Process')
    # مسح المرجع ليس مسحًا آمنًا لذاكرة الجهاز؛ الغرض عدم إبقاء القيمة في المتغير.
    $groqKeyText = $null
}
