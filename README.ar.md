<div align="center">

[English](README.md) | **العربية**

</div>

<div dir="rtl">

# صَارِم — Sarim

**صارم** أداة لحجب المواقع والتطبيقات وقفل الحاسوب بالكامل على Windows 11، صُممت لتصمد أمام محاولات التحايل.
تُنشئ قوائم حجب، وتربطها بجداول أسبوعية، ثم تقفلها فلا يمكن تعديلها أو إيقافها مؤقتًا أو إنهاؤها حتى ينتهي القفل:
بانقضاء مؤقت، أو في موعد مجدول، أو عند إعادة التشغيل التالية، أو بعد كتابة نص عشوائي طويل.

الواجهة عربية أولًا (والإنجليزية متاحة من الإعدادات). ويتكرر الاسم نفسه في كل مكان: مساحات الأسماء،
والملفات التنفيذية (`Sarim.*.exe`)، وأسماء الخدمتين (`Sarim` و`SarimGuardian`)، والأنبوب المسمّى `Sarim_IPC_Pipe`،
ومجلد البيانات `%ProgramData%\Sarim`.

## المزايا

- **حجب المواقع** عبر قسم يديره صارم داخل ملف `hosts` في Windows، مع إيقاف DNS-over-HTTPS في Chrome وEdge وBrave
  طوال فترة الحجب حتى لا يلتف المتصفح عليه.
- **حجب مسارات الروابط والكلمات المفتاحية وعناوين الصفحات** عبر إضافة المتصفح، مثل حجب `youtube.com/shorts/*`
  مع إبقاء بقية `youtube.com` متاحة. وتعرض التبويبات المحجوبة صفحة نظيفة بالوقت المتبقي.
- **حجب التطبيقات**: يُغلق البرنامج المحجوب خلال ثانية تقريبًا، ويُطابَق باسم الملف التنفيذي أو بمساره.
- **قفل محطة العمل (Workstation Lock)**: يقفل جلسة Windows ويُبقي تطبيقات سطح المكتب محجوبة لمدة تحددها.
- **أنماط القفل**: المؤقت، والجدول (فترات أسبوعية متكررة)، والنص العشوائي (اكتب نصًا عشوائيًا طويلًا لفك القفل مبكرًا)،
  وإعادة التشغيل (حتى إعادة تشغيل الجهاز التالية).
- **مقاومة العبث**: خدمتان تعيد كلٌّ منهما تشغيل الأخرى، ومراقب للمتصفح يتصدى لتعطيل الإضافة أو للنوافذ الخاصة،
  ومثبّت يرفض الترقية أو الإزالة أثناء القفل الصارم.
- **واجهة عربية أولًا** مع دعم الإنجليزية، وأيقونة في شريط المهام.

## المتطلبات

- Windows 11 بمعمارية x64، وحساب مسؤول للتثبيت.
- **.NET 10 Desktop Runtime (x64)** و**ASP.NET Core Runtime 10 (x64)**، مثبّتان على مستوى الجهاز. منذ الإصدار 0.5.0
  لم يعد المثبّت يضم .NET؛ فهو يتحقق من وجود البيئتين ويرفض التثبيت (رمز الخروج 1) إن نقصت إحداهما. ولا يُعتدّ
  بالتثبيت لمستخدم واحد، لأن خدمات صارم تعمل بحساب LocalSystem. لتثبيتهما:

  <div dir="ltr">

  ```powershell
  winget install -e --id Microsoft.DotNet.DesktopRuntime.10
  winget install -e --id Microsoft.DotNet.AspNetCore.10
  ```

  </div>

- Chrome أو Edge أو Brave لحجب الروابط والكلمات المفتاحية وعناوين الصفحات.

## التنزيل والتثبيت

1. نزّل `Sarim-Setup-<version>.exe` و`SHA256SUMS.txt` من صفحة **GitHub Releases** الخاصة بالمشروع.
2. تحقق من الملف المنزَّل (اختياري لكنه مستحسن)، في PowerShell داخل مجلد التنزيل:

   <div dir="ltr">

   ```powershell
   (Get-FileHash .\Sarim-Setup-0.5.0.exe -Algorithm SHA256).Hash.ToLower()   # compare with SHA256SUMS.txt
   ```

   </div>

3. شغّله ووافق على طلب صلاحيات المسؤول. يتحدث المثبّت العربية على نسخ Windows العربية والإنجليزية في غيرها.
   يُثبَّت البرنامج في `C:\Program Files\Sarim`، ويسجّل الخدمتين، وينشئ اختصار قائمة ابدأ **صَارِم (Sarim)**،
   ويؤمّن المجلد `C:\ProgramData\Sarim`. بعدها حمّل إضافة المتصفح (انظر
   [تحميل إضافة المتصفح وإحكامها](#تحميل-إضافة-المتصفح-وإحكامها)).
4. **للترقية** شغّل إصدارًا أحدث من `Sarim-Setup-<version>.exe`. تبقى قوائم الحجب والجداول والإعدادات ومفتاح الربط
   المحفوظة في `C:\ProgramData\Sarim` كما هي.
5. **للإزالة** افتح **الإعدادات ← التطبيقات ← التطبيقات المثبّتة ← صَارِم (Sarim)**. يعيد المثبّت إدارة المهام، وسياسات
   DoH في المتصفحات، وسياسة رمز الإضافة، وملف `hosts` إلى حالتها، ثم يسألك هل تحتفظ ببياناتك.

**الأقفال الصارمة تحمي المثبّت أيضًا.** ما دام قفل صارم مفعّلًا، يرفض المثبّت الترقية والإزالة كلتيهما قبل أن يوقف
أو يحذف أي شيء. يتجاوز الخيار `/FORCE` ذلك لأغراض التطوير أو الاسترداد، وكذلك وجود الملف
`C:\ProgramData\Sarim\DEV_BYPASS.flag`.

### التثبيت الصامت (لفرق تقنية المعلومات والسكربتات وwinget)

<div dir="ltr">

```powershell
Sarim-Setup-0.5.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART            # install or upgrade
& "C:\Program Files\Sarim\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART   # uninstall, keeps data
& "C:\Program Files\Sarim\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /PURGEDATA   # uninstall and delete data
```

</div>

| رمز الخروج | المعنى |
|---|---|
| 0 | نجاح |
| 1 | رُفض عند البدء: قفل صارم مفعّل، أو فشل التحقق من القفل، أو تنقص إحدى بيئتي .NET 10 المطلوبتين. عند الإزالة: رُفضت أو فشل التنظيف، ولم يُحذف شيء |
| 7 | رُفض في مرحلة *Preparing to install*: بدأ قفل في الأثناء، أو تعذّر إيقاف الخدمتين |
| 10 | ثُبّتت الملفات، لكن فشل تسجيل الخدمتين أو تشغيلهما |

الرموز الأخرى خاصة بـ Inno Setup نفسه. يكتب المثبّت سجله في `%TEMP%\Setup Log *.txt`، ومخرجات السكربتات في
`%TEMP%\Sarim-Setup-scripts.log`.

### winget

لم يُنشر بعد. بعد قبول البيان (manifest) في `microsoft/winget-pkgs` (انظر
[installer/WINGET.md](installer/WINGET.md)):

<div dir="ltr">

```powershell
winget install --id <Publisher>.Sarim -e        # placeholder id
winget upgrade --id <Publisher>.Sarim -e
winget uninstall --id <Publisher>.Sarim -e
```

</div>

وعندها يثبّت winget بيئتي .NET 10 المطلوبتين تلقائيًا بوصفهما حزمتين تابعتين.

## البنية

| المكوّن | يعمل بصفته | ما يفعله |
|---|---|---|
| `Sarim.Service` | خدمة Windows باسم `Sarim`، بحساب LocalSystem | يقيّم الجداول والأقفال، ويفرض الحجب عبر ملف `hosts` (يُعاد فحصه كل 3 ثوانٍ)، وسياسات DoH في Chrome/Edge/Brave، وقاتل التطبيقات (فحص كل ثانية). يغلق المتصفحات التي توقفت إضافتها عن إرسال نبضات الحياة (6 ثوانٍ). يمكنه تعطيل إدارة المهام أثناء الأقفال الصارمة اختياريًا. ويستضيف الأنبوب المسمّى للواجهة وواجهة الاسترجاع (loopback) للإضافة. |
| `Sarim.Guardian` | خدمة Windows باسم `SarimGuardian`، بحساب LocalSystem | يعيد تشغيل الخدمة إذا أُوقفت، وتعيد الخدمة تشغيله ما دام قفل مفعّلًا (مراقبة متبادلة). |
| `Sarim.UI` | المستخدم المسجَّل دخوله | لوحة تحكم WPF وأيقونة في شريط المهام: قوائم الحجب، ورسّام الجداول، ومعالج القفل، والإعدادات. |
| `Sarim.Extension` | Chrome / Edge / Brave | إضافة Manifest V3 تحجب مسارات الروابط والكلمات المفتاحية وعناوين الصفحات؛ تستعلم `GET /api/rules` وترسل `POST /api/heartbeat` كل ثانيتين. |
| `Sarim.Core` | (مكتبة) | تخزين SQLite (بوضع WAL)، ومحركا الجداول والأقفال، وتحليل القواعد، وعقود IPC. |

<div dir="ltr">

```
 Sarim.UI ──named pipe "Sarim_IPC_Pipe"──┐
                                                  ▼
 Extension ──HTTP 127.0.0.1:41927 + token──▶ Sarim.Service ◀──watches──▶ Sarim.Guardian
                                                  │
                     hosts file · DoH policy · process killer · Task Manager policy
                     %ProgramData%\Sarim\sarim.db
```

</div>

### نموذج الأمان

- **الخدمة تفرض الأقفال أمرًا بأمر.** كل أمر عبر الأنبوب من شأنه تخفيف قفل يُرفض بالرمز `lock_active`، ويشمل ذلك
  حذف القواعد، وتعطيل القوائم أو حذفها، وتعديل الجداول، وإزالة الأقفال، وإيقاف حماية DoH أو إدارة المهام.
  يستطيع أي مستخدم مسجَّل في Windows الاتصال بالأنبوب؛ فقواعد الوصول تحدد من يتصل، لا ما يُسمح به أثناء القفل.
- **الواجهة لا تتحدث إلا مع الخدمة الحقيقية.** تتحقق إصدارات Release من أن مالك الأنبوب هو SYSTEM أو
  Administrators، فلا يستطيع برنامج استولى على اسم الأنبوب أثناء توقف الخدمة أن ينتحل صفتها.
- **واجهة الاسترجاع محمية من أربعة أوجه.** تستمع على `127.0.0.1` فقط، وتشترط الترويسة `X-Sarim-Token` التي تُقارن
  في زمن ثابت. وتُرفض الطلبات ذات ترويسة `Host` غير محلية أو ترويسة `Origin` قادمة من صفحة ويب. ويُقيَّد حجم
  الطلب وعدد الاتصالات بإحكام. يمكنك تدوير الرمز باستبدال `auth.token`، وتلتقط الخدمة الرمز الجديد خلال ثانيتين.
- **أذونات الملفات** (يطبّقها المثبّت، وتعيد الخدمة تطبيقها في كل تشغيل):

  | المسار | SYSTEM وAdministrators | Users |
  |---|---|---|
  | `C:\Program Files\Sarim` | تحكم كامل | قراءة وتنفيذ |
  | `C:\ProgramData\Sarim` | تحكم كامل | عرض محتوى المجلد فقط: لا إنشاء ولا كتابة ولا حذف |
  | `…\auth.token` | تحكم كامل | قراءة (ليعرض التطبيق مفتاح الربط) |
  | `…\sarim.db*`، والنسخ الاحتياطية، و`DEV_BYPASS.flag` | تحكم كامل | لا وصول |

  يُمنع المستخدمون العاديون بحذف صلاحياتهم من قائمة DACL لا ترث من `C:\ProgramData`، **وليس** بإدخالات Deny.
  فمجموعة `BUILTIN\Users` تضم Administrators وSYSTEM أيضًا، وإدخال مثل "Deny Users: Write" كان سيحجب الخدمة
  والمثبّت كذلك.
- **الإجراءات الصارمة معطّلة في إصدارات Debug، وكلما وُجد الملف `C:\ProgramData\Sarim\DEV_BYPASS.flag`.**
  وهي: إغلاق المتصفحات، وإعادة تشغيل الخدمات، وتعطيل إدارة المهام. ويوقف هذا الملف الحجب العادي أيضًا، فهو مفتاح
  الإيقاف الطارئ للمطوّر، ولا يستطيع إنشاءه إلا المسؤولون.

## اختبر المثبّت في Windows Sandbox أولًا

‏Windows Sandbox آلة افتراضية مؤقتة: إغلاقها يمحو كل شيء، بما في ذلك أي قفل عجزت عن الخروج منه.

1. **فعّل Windows Sandbox** (مرة واحدة، من PowerShell بصلاحيات المسؤول، ثم أعد التشغيل):

   <div dir="ltr">

   ```powershell
   Enable-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM -All
   ```

   </div>

2. **ابنِ حزمة تثبيت على جهازك.** يتطلب ذلك .NET 10 SDK دون صلاحيات مسؤول:

   <div dir="ltr">

   ```powershell
   cd <repo>
   powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1 -PackageOnly
   ```

   </div>

   ينشئ هذا المجلد `artifacts\Sarim-package` الذي يضم الملفات الثنائية و`Extension\` و`scripts\` وملف README هذا.
3. **أنشئ الملف `Sarim.wsb`** في أي مكان، واجعل `HostFolder` يشير إلى تلك الحزمة:

   <div dir="ltr">

   ```xml
   <Configuration>
     <MappedFolders>
       <MappedFolder>
         <HostFolder>C:\path\to\repo\artifacts\Sarim-package</HostFolder>
         <SandboxFolder>C:\Sarim</SandboxFolder>
         <ReadOnly>true</ReadOnly>
       </MappedFolder>
     </MappedFolders>
   </Configuration>
   ```

   </div>

4. **انقر نقرًا مزدوجًا على `Sarim.wsb`.** داخل البيئة المعزولة افتح PowerShell (مستخدمها مسؤول) وشغّل:

   <div dir="ltr">

   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass -Force
   C:\Sarim\scripts\install-service.ps1 -PackageDir C:\Sarim
   ```

   </div>

5. **قرّر هل تريد مخرج الطوارئ.** داخل البيئة المعزولة يمكنك تركه معطّلًا واختبار السلوك الصارم الحقيقي، لأن إغلاق
   البيئة هو طريق خروجك. وإن أردت الحجب دون الإجراءات الصارمة فشغّل الأمر التالي من موجّه بصلاحيات المسؤول، واحذف
   الملف مجددًا لإعادة التفعيل:

   <div dir="ltr">

   ```powershell
   New-Item C:\ProgramData\Sarim\DEV_BYPASS.flag -ItemType File
   ```

   </div>

6. **ما ينبغي التحقق منه:**
   - يُظهر `Get-Service Sarim, SarimGuardian` الخدمتين قيد التشغيل، ويفتح اختصار قائمة ابدأ **صَارِم (Sarim)** التطبيق.
   - حمّل الإضافة في Edge من `C:\Program Files\Sarim\Extension` (انظر أدناه) واسمح لها بالعمل في InPrivate.
   - أنشئ قائمة حجب فيها `example.com`، ثم أضف **قفلًا مؤقتًا** مدته 10 دقائق: يُحجب الموقع ولا يمكن تعديل القائمة.
   - `Stop-Service Sarim -Force` ← يعيد Guardian تشغيل الخدمة خلال ثانيتين تقريبًا. وإن أوقفت Guardian بدلًا منها،
     تعيد الخدمة تشغيله خلال 5 ثوانٍ تقريبًا.
   - من الإعدادات فعّل **تعطيل إدارة المهام أثناء الأقفال الصارمة** ثم اقفل مجددًا: تتعطل إدارة المهام، وتعود عند
     انتهاء القفل.
   - يرفض `C:\Sarim\scripts\uninstall-service.ps1` العمل ما دام القفل مفعّلًا. أما مع `-Force` فينجح، وتعود إدارة المهام
     وسياسات DoH وملف `hosts` إلى حالتها.

## تحميل إضافة المتصفح وإحكامها

ينسخ المثبّت الإضافة إلى `C:\Program Files\Sarim\Extension`. ولأن المستخدمين العاديين لا يستطيعون تعديل الملفات هناك،
حمّلها من هذا المجلد لا من المستودع.

1. افتح `chrome://extensions` أو `edge://extensions` أو `brave://extensions`.
2. فعّل **Developer mode**، ثم انقر **Load unpacked** واختر `C:\Program Files\Sarim\Extension`.
3. تأكد أن المعرّف هو `nchhojnakfljknoeapdbdifkhlfbekee`. يثبّته الحقل `key` في البيان، ولا تقبل الخدمة إلا هذا المصدر.
4. افتح **Details** الخاصة بالإضافة وفعّل **Allow in Incognito** (في Edge: **Allow in InPrivate**، وفي Brave:
   **Allow in Private**). تُرفض نبضات الحياة بدونه عن قصد: فالإضافة لا ترى النوافذ الخاصة، فلا تُعدّ محمية.
5. **الربط** يتم تلقائيًا في العادة، إذ تنشر الخدمة الرمز سياسةً للمتصفح. وإن ذكرت النافذة المنبثقة أن الإضافة غير
   مرتبطة، فافتح التطبيق ← الإعدادات ← **نسخ مفتاح الربط** (Copy pairing key بالإنجليزية) والصقه في النافذة المنبثقة للإضافة.
6. **ما يُحكم الإضافة في مكانها:** ما دام حجب للويب مفعّلًا، يُغلق أي متصفح Chrome/Edge/Brave لم يرسل نبضة حياة
   خلال 6 ثوانٍ. ويشمل ذلك الإضافة المعطّلة أو المحذوفة، والنوافذ الخاصة إذا لم يُسمح للإضافة بها. وإن تعذّر الوصول
   إلى الخدمة، تحجب الإضافة كل المواقع عدا العناوين المحلية حتى يعود الاتصال.

> قد يحذّر Chrome عند بدء التشغيل من إضافات وضع المطوّر؛ وهذا متوقع مع الإضافات المحمّلة دون حزمة.

## التثبيت على جهازك الأساسي بنظام Windows 11

المتطلبات: كل ما ورد في [المتطلبات](#المتطلبات)، إضافة إلى [.NET 10 SDK](https://dotnet.microsoft.com/download) (للنشر فقط).

1. **جرّب الحزمة في Windows Sandbox أولًا** (انظر أعلاه).
2. **التثبيت.** من مجلد المستودع شغّل:

   <div dir="ltr">

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1
   ```

   </div>

   يطلب السكربت صلاحيات المسؤول، ثم:
   - ينشر إصدارات Release إلى `C:\Program Files\Sarim` ويؤمّن المجلدين
   - يسجّل `Sarim` (الاسم المعروض `صَارِم — Sarim Focus Service`) و`SarimGuardian` خدمتين تلقائيتين بحساب LocalSystem،
     تُعاد كلٌّ منهما بعد ثانية من أي فشل، حتى 3 مرات يوميًا
   - ينشئ اختصار قائمة ابدأ **صَارِم (Sarim)** ويشغّل الخدمتين

   للتثبيت من حزمة بُنيت بالخيار `-PackageOnly` استخدم `-PackageDir <folder>`.
3. **تحقق** من أن `Get-Service Sarim, SarimGuardian` يُظهر الخدمتين قيد التشغيل، ثم افتح **صَارِم (Sarim)** من قائمة
   ابدأ وحمّل الإضافة في كل متصفح تستخدمه.
4. **للترقية** شغّل المثبّت مجددًا. تبقى قوائم الحجب والجداول والأقفال المفعّلة، ويستأنف القفل المفعّل عمله فور بدء
   الخدمة الجديدة.
5. **للإزالة:**

   <div dir="ltr">

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\uninstall-service.ps1
   ```

   </div>

   - يرفض العمل ما دام قفل صارم مفعّلًا. الخيار `-Force` مخصص للتطوير والاسترداد فقط.
   - يوقف Guardian أولًا ثم الخدمة، ويحذف الاثنتين.
   - يعيد إدارة المهام لكل المستخدمين، بمن فيهم غير المسجّلين حاليًا، ويعيد سياسات DoH في المتصفحات. ويحذف كذلك
     سياسة رمز الإضافة وينظّف ملف `hosts`.
   - يحذف `C:\Program Files\Sarim` والاختصار، ثم يسألك هل تحتفظ بالمجلد `C:\ProgramData\Sarim` أو تحذفه.
     أضف `-Data Keep` أو `-Data Delete` لتجاوز السؤال.
   - أزِل الإضافة من كل متصفح بنفسك.

**إذا حُبست خارج جهازك عن طريق الخطأ:** أنشئ الملف `C:\ProgramData\Sarim\DEV_BYPASS.flag` من موجّه بصلاحيات
المسؤول، في الوضع الآمن إن لزم. يُرفع كل حجب خلال ثوانٍ، ويعمل برنامج الإزالة بعدها دون `-Force`.

## تنبيه حول القفل الصارم وإجراءات فرض الحماية

الأقفال الصارمة (المؤقت، والجدول، والنص العشوائي، وإعادة التشغيل) وقفل محطة العمل **مصممة ليصعب تجاوزها**.
وأثناء تفعيل أيٍّ منها قد يقوم صارم بما يلي:

- إغلاق التطبيقات المحجوبة، وإغلاق Chrome أو Edge أو Brave إذا توقفت إضافة صارم عن الاستجابة
- تعديل ملف `hosts` وسياسات DNS في المتصفحات، وقفل جلسة Windows
- تعطيل إدارة المهام
- رفض إيقاف صارم أو تعديله أو إزالته (يتحقق من ذلك المثبّت و`uninstall-service.ps1` كلاهما) حتى ينتهي القفل

أنت من يختار كل حجب وقفل تضبطه، وأنت المسؤول عنه. قبل أن تقفل، تأكد أنك لن تحتاج تطبيقًا أو موقعًا محجوبًا أو
الجهاز نفسه خلال تلك المدة. يُقدَّم صارم **"كما هو"، دون أي ضمان من أي نوع**، ولا يتحمل مؤلفوه أي مسؤولية عن عمل ضائع
أو مواعيد فائتة أو أي خسارة أخرى يسببها قفل ضبطته بنفسك. انظر [LICENSE](LICENSE) للاطلاع على الشروط كاملة
(النص الملزم هو النص الإنجليزي). وإن قفلت على نفسك خطأً، فخطوة الاسترداد أعلاه (`DEV_BYPASS.flag`) ترفع كل حجب،
لكنها تتطلب صلاحيات المسؤول، فاحتفظ بحساب مسؤول يمكنك استخدامه.

## الترخيص وإشعارات الطرف الثالث

صارم مشروع مفتوح المصدر بموجب [رخصة MIT](LICENSE). ويتضمن خط IBM Plex Sans Arabic (برخصة SIL Open Font License 1.1)
ومكتبات من أطراف ثالثة مثل WPF-UI وCommunityToolkit.Mvvm وMicrosoft.Data.Sqlite وSQLitePCLRaw؛ وتجد إشعارات
حقوق النشر ونصوص تراخيصها في [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). ينسخ المثبّت الملفين
`LICENSE.txt` و`THIRD-PARTY-NOTICES.txt` إلى `C:\Program Files\Sarim`.

صارم مشروع مستقل، لا يرتبط بأي جهة تصنع برامج أخرى للإنتاجية أو التركيز أو الحجب، ولا تؤيده أو ترعاه أي منها.
جميع العلامات التجارية ملك لأصحابها.

## التطوير

<div dir="ltr">

```powershell
dotnet build              # Debug: strict measures are compiled out
dotnet test               # xUnit: schedules, locks, rules, IPC, hardening
cd tests\Sarim.Extension.Tests; npm test; npm run e2e   # extension unit and end-to-end tests
```

</div>

يستخدم `dotnet run --project src\Sarim.Service` المجلد `src\Sarim.Service\dev-data\`، بما فيه نسخة من ملف hosts،
فلا يلمس التطوير ملف `hosts` الحقيقي ولا `%ProgramData%` أبدًا. انظر [CLAUDE.md](CLAUDE.md) للمواصفات.

### بناء المثبّت

يتطلب .NET 10 SDK وInno Setup 6.3 أو أحدث (`winget install -e --id JRSoftware.InnoSetup`). لا حاجة لصلاحيات المسؤول،
ولا يُثبَّت شيء على جهاز البناء:

<div dir="ltr">

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1             # version from Sarim.UI.csproj
powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1 -Version 0.5.0
```

</div>

يشغّل `install-service.ps1 -PackageOnly` (← `artifacts\Sarim-package`)، ثم يترجم `installer\Sarim.iss` إلى
`artifacts\Sarim-Setup-<version>.exe` ويكتب `artifacts\SHA256SUMS.txt`. المثبّت نفسه ينسخ الملفات فقط، ويستدعي
`install-service.ps1 -StopOnly` / `-SkipCopy` و`uninstall-service.ps1 -CheckLockOnly` / `-KeepInstallDir` لكل ما عدا ذلك،
فتتشارك السكربتات اليدوية والمثبّت تنفيذًا واحدًا. نص المعالج العربي مضمَّن في `installer\Languages\Arabic.isl`، فلا
تعتمد عملية البناء على الترجمات التي يشحنها Inno Setup. ويجب ألا يتغير `AppId` في `Sarim.iss` أبدًا، فبه تتعرف الترقيات
وwinget على التطبيق المثبّت.

### الإصدار

ارفع قيمة `<Version>` في `src\Sarim.UI\Sarim.UI.csproj`، وأودِع التغيير، ثم ادفع وسمًا مطابقًا:

<div dir="ltr">

```powershell
git tag v0.5.0
git push origin v0.5.0
```

</div>

يتحقق `.github/workflows/release.yml` من تطابق الوسم مع `<Version>`، ويشغّل `dotnet test -c Release`، ويبني المثبّت،
وينشر GitHub Release يضم `Sarim-Setup-<version>.exe` و`SHA256SUMS.txt`. أما تشغيله يدويًا
(**Actions ← Release ← Run workflow**) فينشئ مسودة إصدار لقيمة `<Version>` الحالية.

</div>
