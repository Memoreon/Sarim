<div align="center">

[English](README.md) | **العربية**

</div>

<div dir="rtl">

# صَارِم — Sarim

**صَارِم** أداة لحظر المواقع والتطبيقات وقفل الجهاز بالكامل على نظام Windows 11، صُمّمت لتصمد أمام محاولات التحايل.
تتيح لك إنشاء قوائم حظر، وربطها بجداول أسبوعية، ثم قفلها بحيث لا يمكن تعديلها أو إيقافها مؤقتًا أو إنهاؤها حتى ينتهي القفل:
بانقضاء مؤقت محدد، أو في موعد مجدول، أو عند إعادة التشغيل التالية، أو بعد كتابة نص عشوائي طويل.

الواجهة مصممة باللغة العربية أساسًا (مع توفّر الإنجليزية في الإعدادات). ويُستخدم الاسم نفسه في جميع مكونات المشروع:
مساحات الأسماء، والملفات التنفيذية (`Sarim.*.exe`)، وأسماء الخدمتين (`Sarim` و`SarimGuardian`)، وقناة الاتصال المحلية
(Named Pipe) باسم `Sarim_IPC_Pipe`، ومجلد البيانات `%ProgramData%\Sarim`.

## المزايا

- **حظر المواقع** عبر قسم يديره صارم داخل ملف `hosts` في Windows، مع إيقاف DNS-over-HTTPS في Chrome وEdge وBrave
  طوال فترة الحظر حتى لا يتمكن المتصفح من تجاوز الحظر.
- **حظر مسارات الروابط والكلمات المفتاحية وعناوين الصفحات** عبر إضافة المتصفح، مثل حظر `youtube.com/shorts/*`
  مع إبقاء بقية `youtube.com` متاحة. وتعرض التبويبات المحظورة صفحة واضحة تعرض الوقت المتبقي.
- **حظر التطبيقات**: يُغلق التطبيق المحظور خلال ثانية تقريبًا، بالاعتماد على اسم الملف التنفيذي أو مساره.
- **قفل الجهاز الكامل (Workstation Lock)**: يقفل جلسة Windows ويُبقي تطبيقات سطح المكتب محظورة لمدة تحددها.
- **أنماط القفل**: المؤقت، والجدول (فترات أسبوعية متكررة)، والنص العشوائي (اكتب نصًا عشوائيًا طويلًا لفتح القفل مبكرًا)،
  وإعادة التشغيل (حتى إعادة تشغيل الجهاز التالية).
- **مقاومة العبث**: خدمتان تعيد كلٌّ منهما تشغيل الأخرى، وآلية مراقبة للمتصفح تتصدى لتعطيل الإضافة أو للنوافذ الخاصة،
  ومثبّت يرفض الترقية أو إلغاء التثبيت أثناء القفل الصارم.
- **واجهة عربية بالأساس** مع دعم اللغة الإنجليزية، وأيقونة في شريط المهام.

## المتطلبات

- نظام Windows 11 بمعمارية x64، وحساب مسؤول للتثبيت.
- **.NET 10 Desktop Runtime (x64)** و**ASP.NET Core Runtime 10 (x64)**، مثبّتان على مستوى الجهاز. منذ الإصدار 0.5.0
  لم يعد المثبّت يُضمّن .NET؛ فهو يتحقق من وجود البيئتين ويرفض التثبيت (رمز الخروج 1) إذا كانت إحداهما غير مثبّتة.
  ولا يكفي التثبيت لمستخدم واحد فقط، لأن خدمات صارم تعمل بحساب LocalSystem. لتثبيتهما:

  <div dir="ltr">

  ```powershell
  winget install -e --id Microsoft.DotNet.DesktopRuntime.10
  winget install -e --id Microsoft.DotNet.AspNetCore.10
  ```

  </div>

- متصفح Chrome أو Edge أو Brave لحظر مسارات الروابط والكلمات المفتاحية وعناوين الصفحات.

## التنزيل والتثبيت

1. نزّل `Sarim-Setup-<version>.exe` و`SHA256SUMS.txt` من صفحة **GitHub Releases** الخاصة بالمشروع.
2. تحقّق من سلامة الملف المنزَّل (اختياري لكنه يُنصح به) عبر PowerShell داخل مجلد التنزيل:

   <div dir="ltr">

   ```powershell
   (Get-FileHash .\Sarim-Setup-0.5.0.exe -Algorithm SHA256).Hash.ToLower()   # compare with SHA256SUMS.txt
   ```

   </div>

3. شغّله ووافق على طلب صلاحيات المسؤول. يعرض المثبّت واجهته بالعربية على نسخ Windows العربية، وبالإنجليزية على غيرها.
   يُثبَّت البرنامج في `C:\Program Files\Sarim`، ويسجّل الخدمتين، وينشئ اختصار قائمة ابدأ **صَارِم (Sarim)**،
   ويؤمّن المجلد `C:\ProgramData\Sarim`. بعدها حمّل إضافة المتصفح (انظر
   [تحميل إضافة المتصفح وتأمينها](#تحميل-إضافة-المتصفح-وتأمينها)).
4. **للترقية** شغّل إصدارًا أحدث من `Sarim-Setup-<version>.exe`. تبقى قوائم الحظر والجداول والإعدادات ومفتاح الربط
   المحفوظة في `C:\ProgramData\Sarim` كما هي.
5. **لإلغاء التثبيت** افتح **الإعدادات ← التطبيقات ← التطبيقات المثبّتة ← صَارِم (Sarim)**. يعيد برنامج إلغاء التثبيت
   مدير المهام، وسياسات DoH في المتصفحات، وسياسة رمز الإضافة، وملف `hosts` إلى وضعها الطبيعي، ثم يسألك عمّا إذا كنت
   ترغب في الاحتفاظ ببياناتك.

**الأقفال الصارمة تحمي المثبّت أيضًا.** ما دام قفل صارم نشطًا، يرفض المثبّت الترقية وإلغاء التثبيت معًا قبل إيقاف أي خدمة
أو حذف أي ملف. يتجاوز الخيار `/FORCE` ذلك لأغراض التطوير أو الاسترداد، وكذلك وجود الملف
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
| 1 | رُفض عند البدء: وجود قفل صارم نشط، أو فشل التحقق من القفل، أو نقص إحدى بيئتي .NET 10 المطلوبتين. وعند إلغاء التثبيت: رُفضت العملية أو فشل التنظيف، ولم يُحذف شيء |
| 7 | رُفض في مرحلة *Preparing to install*: بدأ قفل أثناء ذلك، أو تعذّر إيقاف الخدمتين |
| 10 | ثُبّتت الملفات، لكن فشل تسجيل الخدمتين أو تشغيلهما |

الرموز الأخرى خاصة بـ Inno Setup نفسه. يكتب المثبّت سجله الخاص في `%TEMP%\Setup Log *.txt`. أما سكربتات التثبيت فلا
تُشغَّل من `%TEMP%` ولا تكتب سجلاتها فيه: إذ ينسخها المثبّت إلى مجلد لا يصل إليه إلا المسؤولون،
`%SystemRoot%\Temp\SarimSetup-<random>`، ويحذفه عند الانتهاء. وإذا فشل أحد السكربتات، يُحتفظ بسجله
`Sarim-Setup-scripts.log` في ذلك المجلد وتعرض رسالة الخطأ مساره.

### winget

لم يُنشر بعد. بعد قبول ملف البيان (manifest) في `microsoft/winget-pkgs` (انظر
[installer/WINGET.md](installer/WINGET.md)):

<div dir="ltr">

```powershell
winget install --id <Publisher>.Sarim -e        # placeholder id
winget upgrade --id <Publisher>.Sarim -e
winget uninstall --id <Publisher>.Sarim -e
```

</div>

وعندها يثبّت winget بيئتي .NET 10 المطلوبتين تلقائيًا باعتبارهما اعتماديتين (dependencies) للحزمة.

## البنية

| المكوّن | يعمل بصفته | ما يفعله |
|---|---|---|
| `Sarim.Service` | خدمة Windows باسم `Sarim`، بحساب LocalSystem | يقيّم الجداول والأقفال، ويفرض الحظر عبر ملف `hosts` (يُعاد فحصه كل 3 ثوانٍ)، وسياسات DoH في Chrome/Edge/Brave، وأداة إغلاق التطبيقات المحظورة (فحص كل ثانية). يغلق المتصفحات التي توقفت إضافتها عن إرسال إشارات التحقق (heartbeat) خلال 6 ثوانٍ. يمكنه تعطيل مدير المهام أثناء الأقفال الصارمة اختياريًا. ويستضيف قناة الاتصال المحلية (Named Pipe) للواجهة، وواجهة البرمجة المحلية (Loopback API) للإضافة. |
| `Sarim.Guardian` | خدمة Windows باسم `SarimGuardian`، بحساب LocalSystem | يعيد تشغيل الخدمة إذا أُوقفت، وتعيد الخدمة تشغيله ما دام قفل نشطًا (مراقبة متبادلة). |
| `Sarim.UI` | المستخدم المسجَّل دخوله | لوحة تحكم WPF وأيقونة في شريط المهام: قوائم الحظر، ومحرّر الجداول الزمنية، ومعالج القفل، والإعدادات. |
| `Sarim.Extension` | Chrome / Edge / Brave | إضافة Manifest V3 تحظر مسارات الروابط والكلمات المفتاحية وعناوين الصفحات؛ تستعلم عن القواعد عبر `GET /api/rules` وترسل إشارة تحقق عبر `POST /api/heartbeat` كل ثانيتين. |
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

- **تفرض الخدمة الأقفال على مستوى كل أمر.** كل أمر عبر قناة الاتصال المحلية يؤدي إلى تخفيف قفل نشط يُرفض بالرمز
  `lock_active`، ويشمل ذلك حذف القواعد، وتعطيل قوائم الحظر أو حذفها، وتعديل الجداول، وإزالة الأقفال، وإيقاف حماية DoH
  أو مدير المهام. يستطيع أي مستخدم مسجَّل دخوله في Windows الاتصال بالقناة؛ فقواعد الوصول تحدد من يتصل، لا ما يُسمح
  به أثناء القفل.
- **لا تتواصل الواجهة إلا مع الخدمة الأصلية.** تتحقق إصدارات Release من أن مالك قناة الاتصال هو SYSTEM أو
  Administrators، فلا يستطيع أي برنامج استولى على اسم القناة أثناء توقف الخدمة أن ينتحل صفتها.
- **واجهة البرمجة المحلية (Loopback API) محمية من أربع جهات.** تستمع على `127.0.0.1` فقط، وتشترط الترويسة
  `X-Sarim-Token` التي تُقارن في زمن ثابت (constant-time). وتُرفض الطلبات ذات ترويسة `Host` غير محلية أو ترويسة
  `Origin` قادمة من صفحة ويب. ويُقيَّد حجم الطلب وعدد الاتصالات بإحكام. يمكنك تغيير الرمز (تدويره) باستبدال محتوى
  `auth.token`، وتعتمد الخدمة الرمز الجديد خلال ثانيتين.
- **أذونات الملفات** (يطبّقها المثبّت، وتعيد الخدمة تطبيقها عند كل تشغيل):

  | المسار | SYSTEM وAdministrators | Users |
  |---|---|---|
  | `C:\Program Files\Sarim` | تحكم كامل | قراءة وتنفيذ |
  | `C:\ProgramData\Sarim` | تحكم كامل | عرض محتوى المجلد فقط: لا إنشاء ولا كتابة ولا حذف |
  | `…\auth.token` | تحكم كامل | قراءة (ليعرض التطبيق مفتاح الربط) |
  | `…\sarim.db*`، والنسخ الاحتياطية، و`DEV_BYPASS.flag` | تحكم كامل | دون صلاحية وصول |

  يُقيَّد المستخدمون العاديون بإزالة صلاحياتهم من قائمة DACL لا ترث من `C:\ProgramData`، **وليس** بإدخالات Deny.
  فمجموعة `BUILTIN\Users` تضم Administrators وSYSTEM أيضًا، وإدخال مثل "Deny Users: Write" كان سيحجب الخدمة
  والمثبّت كذلك.
- **الإجراءات الصارمة معطّلة في إصدارات Debug، وكلما وُجد الملف `C:\ProgramData\Sarim\DEV_BYPASS.flag`.**
  وهي: إغلاق المتصفحات، وإعادة تشغيل الخدمات، وتعطيل مدير المهام. ويوقف هذا الملف الحظر العادي أيضًا، فهو مفتاح
  الإيقاف الطارئ للمطوّر، ولا يستطيع إنشاءه إلا المسؤولون.

## اختبر المثبّت في Windows Sandbox أولًا

يُعدّ Windows Sandbox آلة افتراضية مؤقتة: إغلاقها يمحو كل شيء، بما في ذلك أي قفل تعذّر عليك إنهاؤه.

1. **فعّل Windows Sandbox** (مرة واحدة، من PowerShell بصلاحيات المسؤول، ثم أعد التشغيل):

   <div dir="ltr">

   ```powershell
   Enable-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM -All
   ```

   </div>

2. **ابنِ حزمة تثبيت على جهازك.** يتطلب ذلك .NET 10 SDK دون الحاجة إلى صلاحيات مسؤول:

   <div dir="ltr">

   ```powershell
   cd <repo>
   powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1 -PackageOnly
   ```

   </div>

   ينشئ هذا الأمر المجلد `artifacts\Sarim-package` الذي يضم الملفات الثنائية و`Extension\` و`scripts\` وملف README هذا.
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

5. **قرّر ما إذا كنت تريد تفعيل خيار التجاوز الطارئ.** داخل البيئة المعزولة يمكنك تركه معطّلًا واختبار السلوك الصارم
   الحقيقي، إذ يكفي إغلاق البيئة المعزولة للخروج في أي وقت. وإن أردت الحظر دون الإجراءات الصارمة فشغّل الأمر التالي
   من نافذة PowerShell بصلاحيات المسؤول، ثم احذف الملف مجددًا لإعادة تفعيل الحماية:

   <div dir="ltr">

   ```powershell
   New-Item C:\ProgramData\Sarim\DEV_BYPASS.flag -ItemType File
   ```

   </div>

6. **ما ينبغي التحقق منه:**
   - يُظهر `Get-Service Sarim, SarimGuardian` الخدمتين قيد التشغيل، ويفتح اختصار قائمة ابدأ **صَارِم (Sarim)** التطبيق.
   - حمّل إضافة المتصفح في Edge من `C:\Program Files\Sarim\Extension` (انظر أدناه) واسمح لها بالعمل في InPrivate.
   - أنشئ قائمة حظر فيها `example.com`، ثم أضف **قفلًا مؤقتًا** مدته 10 دقائق: يُحظر الموقع ولا يمكن تعديل القائمة.
   - `Stop-Service Sarim -Force` ← يعيد Guardian تشغيل الخدمة خلال ثانيتين تقريبًا. وإن أوقفت Guardian بدلًا منها،
     تعيد الخدمة تشغيله خلال 5 ثوانٍ تقريبًا.
   - من الإعدادات فعّل **تعطيل مدير المهام أثناء الأقفال الصارمة** ثم فعّل القفل مجددًا: يتعطّل مدير المهام، ويعود للعمل
     عند انتهاء القفل.
   - يرفض `C:\Sarim\scripts\uninstall-service.ps1` العمل ما دام القفل نشطًا. أما مع `-Force` فينجح، وتعود إعدادات
     مدير المهام وسياسات DoH وملف `hosts` إلى وضعها الطبيعي.

## تحميل إضافة المتصفح وتأمينها

ينسخ المثبّت الإضافة إلى `C:\Program Files\Sarim\Extension`. ولأن المستخدمين العاديين لا يستطيعون تعديل الملفات هناك،
حمّلها من هذا المجلد لا من المستودع.

1. افتح `chrome://extensions` أو `edge://extensions` أو `brave://extensions`.
2. فعّل **Developer mode**، ثم انقر **Load unpacked** واختر `C:\Program Files\Sarim\Extension`.
3. تأكد أن المعرّف هو `nchhojnakfljknoeapdbdifkhlfbekee`. يثبّته الحقل `key` في ملف البيان (manifest)، ولا تقبل الخدمة
   الاتصال إلا من هذا المصدر.
4. افتح **Details** الخاصة بالإضافة وفعّل **Allow in Incognito** (في Edge: **Allow in InPrivate**، وفي Brave:
   **Allow in Private**). تُرفض إشارات التحقق (heartbeat) بدونه عن قصد، لأن الإضافة لا ترى النوافذ الخاصة، وبالتالي
   لا تُعدّ محمية.
5. عادةً ما يتم **الربط** تلقائيًا، إذ تنشر الخدمة الرمز عبر سياسات المتصفح. وإن ذكرت النافذة المنبثقة أن الإضافة غير
   مرتبطة، فافتح التطبيق ← الإعدادات ← **نسخ مفتاح الربط** (Copy pairing key بالإنجليزية) والصقه في النافذة المنبثقة للإضافة.
6. **كيف يحمي صارم الإضافة من التعطيل:** ما دام حظر المواقع نشطًا، يُغلق أي متصفح Chrome أو Edge أو Brave لا يرسل إشارة
   تحقق خلال 6 ثوانٍ. ويشمل ذلك الإضافة المعطّلة أو المحذوفة، والنوافذ الخاصة إذا لم يُسمح للإضافة بالعمل فيها. وإن تعذّر
   الوصول إلى الخدمة، تحظر الإضافة كل المواقع عدا العناوين المحلية حتى يعود الاتصال.

> قد يحذّر Chrome عند بدء التشغيل من إضافات وضع المطوّر؛ وهذا متوقع مع الإضافات المحمّلة يدويًا (غير المضغوطة).

## التثبيت على جهازك الأساسي بنظام Windows 11

المتطلبات: كل ما ورد في [المتطلبات](#المتطلبات)، إضافة إلى [.NET 10 SDK](https://dotnet.microsoft.com/download) (مطلوب لعملية البناء والنشر فقط).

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
3. **تحقّق** من أن `Get-Service Sarim, SarimGuardian` يُظهر الخدمتين قيد التشغيل، ثم افتح **صَارِم (Sarim)** من قائمة
   ابدأ وحمّل إضافة المتصفح في كل متصفح تستخدمه.
4. **للترقية** شغّل المثبّت مجددًا. تبقى قوائم الحظر والجداول والأقفال النشطة كما هي، ويستأنف القفل النشط عمله فور بدء
   الخدمة الجديدة.
5. **لإلغاء التثبيت:**

   <div dir="ltr">

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\uninstall-service.ps1
   ```

   </div>

   - يرفض العمل ما دام قفل صارم نشطًا. الخيار `-Force` مخصص للتطوير والاسترداد فقط.
   - يوقف خدمة Guardian أولًا ثم الخدمة الرئيسية، ويحذف كلتيهما.
   - يعيد مدير المهام لجميع المستخدمين، بمن فيهم غير المسجَّل دخولهم حاليًا، ويعيد سياسات DoH في المتصفحات. ويحذف كذلك
     سياسة رمز الإضافة وينظّف ملف `hosts`.
   - يحذف `C:\Program Files\Sarim` والاختصار، ثم يسألك عمّا إذا كنت ترغب في الاحتفاظ بالمجلد `C:\ProgramData\Sarim`
     أو حذفه. أضف `-Data Keep` أو `-Data Delete` لتجاوز السؤال.
   - أزِل إضافة المتصفح يدويًا من كل متصفح.

**إذا أُقفل جهازك عن طريق الخطأ:** أنشئ الملف `C:\ProgramData\Sarim\DEV_BYPASS.flag` من نافذة أوامر بصلاحيات
المسؤول، في الوضع الآمن إن لزم الأمر. يُرفع كل حظر خلال ثوانٍ، ويعمل سكربت إلغاء التثبيت بعدها دون الحاجة إلى `-Force`.

## تنبيه حول القفل الصارم وإجراءات فرض الحماية

الأقفال الصارمة (المؤقت، والجدول، والنص العشوائي، وإعادة التشغيل) وقفل الجهاز الكامل **مصممة ليصعب تجاوزها**.
وأثناء تفعيل أيٍّ منها قد يقوم صارم بما يلي:

- إغلاق التطبيقات المحظورة، وإغلاق Chrome أو Edge أو Brave إذا توقفت إضافة صارم عن الاستجابة
- تعديل ملف `hosts` وسياسات DNS في المتصفحات، وقفل جلسة Windows
- تعطيل مدير المهام
- رفض إيقاف صارم أو تعديله أو إلغاء تثبيته (يتحقق من ذلك المثبّت و`uninstall-service.ps1` كلاهما) حتى ينتهي القفل

أنت من يختار كل حظر وقفل تضبطه، وأنت المسؤول عنه. قبل أن تقفل، تأكد أنك لن تحتاج تطبيقًا أو موقعًا محظورًا أو
الجهاز نفسه خلال تلك المدة. يُقدَّم صارم **"كما هو"، دون أي ضمان من أي نوع**، ولا يتحمل مؤلفوه أي مسؤولية عن عمل ضائع
أو مواعيد فائتة أو أي خسارة أخرى يسببها قفل ضبطته بنفسك. انظر [LICENSE](LICENSE) للاطلاع على الشروط كاملة
(النص الملزم هو النص الإنجليزي). وإذا فعّلت قفلًا على نفسك عن طريق الخطأ، فإن خطوة الاسترداد أعلاه
(`DEV_BYPASS.flag`) ترفع كل حظر، لكنها تتطلب صلاحيات المسؤول، لذا احرص على الاحتفاظ بحساب مسؤول يمكنك استخدامه.

## الترخيص وإشعارات الطرف الثالث

صارم مشروع مفتوح المصدر بموجب [رخصة MIT](LICENSE). ويتضمن خط IBM Plex Sans Arabic (برخصة SIL Open Font License 1.1)
ومكتبات من أطراف ثالثة مثل WPF-UI وCommunityToolkit.Mvvm وMicrosoft.Data.Sqlite وSQLitePCLRaw؛ وتجد إشعارات
حقوق النشر ونصوص تراخيصها في [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). ينسخ المثبّت الملفين
`LICENSE.txt` و`THIRD-PARTY-NOTICES.txt` إلى `C:\Program Files\Sarim`.

صارم مشروع مستقل، لا يرتبط بأي جهة تصنع برامج أخرى للإنتاجية أو التركيز أو الحظر، ولا تؤيده أو ترعاه أي منها.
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

يشغّل `install-service.ps1 -PackageOnly` (← `artifacts\Sarim-package`)، ثم يبني الملف `installer\Sarim.iss` إلى
`artifacts\Sarim-Setup-<version>.exe` ويكتب `artifacts\SHA256SUMS.txt`. المثبّت نفسه ينسخ الملفات فقط، ويستدعي
`install-service.ps1 -StopOnly` / `-SkipCopy` و`uninstall-service.ps1 -CheckLockOnly` / `-KeepInstallDir` لكل ما عدا ذلك،
فتتشارك السكربتات اليدوية والمثبّت تنفيذًا واحدًا. نص المعالج العربي مضمَّن في `installer\Languages\Arabic.isl`، فلا
تعتمد عملية البناء على الترجمات المدمجة مع Inno Setup. ويجب ألا يتغير `AppId` في `Sarim.iss` أبدًا، فبه تتعرف الترقيات
وwinget على التطبيق المثبّت.

### الإصدار

حدّث قيمة `<Version>` في `src\Sarim.UI\Sarim.UI.csproj`، واعتمد التغيير (commit)، ثم ادفع وسمًا (tag) مطابقًا:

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
