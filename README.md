# University Academic Records — UARMS

نظام سجلات أكاديمية جامعية كتطبيق سطح مكتب شبكي للـ Windows.
الفرع الرئيسي يبدأ من جديد باستخدام C# و.NET 10 وWPF وASP.NET Core. النسخة السابقة (Flask/React) محفوظة في الفرع `archive/flask-react-2026-12-21`.

## الحالة الحالية
- هيكل مستقل للواجهة والخادم والمنطق الأكاديمي ومحرك قراءة Excel وقاعدة البيانات والتقارير والاختبارات.
- واجهة اتصال عربية RTL تعمل مع نقطة فحص HTTPS.
- تعريف محاولات الدور الأول والثاني والقرار وحقول درجات كل مادة، ونماذج معاينة الاستيراد.
- لم تنفذ بعد قراءة المصنفات الكاملة أو قاعدة بيانات SQL Server أو تسجيل الدخول أو اعتماد الدرجات.

## تشغيل نسخة التطوير
المتطلبات: Windows 10/11، .NET 10 SDK. Visual Studio مع مكونات تطوير سطح المكتب .NET وASP.NET اختياري.

من مجلد المستودع:

```powershell
dotnet --list-sdks
dotnet restore UARMS.slnx
dotnet build UARMS.slnx
dotnet test tests/UARMS.Tests/UARMS.Tests.csproj
dotnet dev-certs https --trust
dotnet run --project src/UARMS.Server --launch-profile https
```

اترك نافذة الخادم مفتوحة، وفي نافذة PowerShell ثانية من مجلد المستودع:

```powershell
dotnet run --project src/UARMS.Desktop
```

في التطبيق اضغط **فحص الاتصال** مع العنوان `https://localhost:7243`.

## الهيكل
راجع [المعمارية](docs/architecture.md). جميع ملفات الطلاب والدرجات الحقيقية وقواعد البيانات والمفاتيح تبقى خارج GitHub. النسخة التأسيسية محلية فقط وليست جاهزة للنشر الشبكي الفعلي أو استيراد بيانات رسمية.
