# دليل معمارية النظام ومنظومة الأمان والمصادقة (M1 Deep Dive Guide)

> **وثيقة مرجعية شاملة** تشرح بالتفصيل المعمارية المتبعة، القرارات التقنية، منظومة المصادقة والأمان، تقنية الـ `FamilyId` لكشف سرقة التوكن، ونظام الصلاحيات الديناميكي (Dynamic RBAC) وإدارة المشرفين المنفذة في المرحلة الأولى (M1).

---

## فهرس المحتويات
1. [معمارية النظام والأنماط البرمجية (Clean Architecture & Design Patterns)](#1-معمارية-النظام-والأنماط-البرمجية)
2. [قرارات الأداء والترخيص (ADR Decisions)](#2-قرارات-الأداء-والترخيص)
3. [منظومة المصادقة وإدارة الجلسات (Authentication & Identity)](#3-منظومة-المصادقة-وإدارة-الجلسات)
4. [شرح تفصيلي ومبسط لتقنية الـ Family ID (Token Family & Reuse Detection)](#4-شرح-تفصيلي-ومبسط-لتقنية-الـ-family-id)
5. [منظومة الصلاحيات الديناميكية (Dynamic RBAC)](#5-منظومة-الصلاحيات-الديناميكية)
6. [لوحة تحكم الإدارة وحماية القفل الذاتي (Admin Management & Lockout Protection)](#6-لوحة-تحكم-الإدارة-وحماية-القفل-الذاتي)
7. [مغذي البيانات المبدئية (Database Seeder) ومعالجة التزامن](#7-مغذي-البيانات-المبدئية)
8. [إصلاح ترجمة الفلتر العام للحذف الناعم في EF Core 10](#8-إصلاح-ترجمة-الفلتر-العام-للحذف-الناعم)
9. [استراتيجية الاختبارات المؤتمتة (Automated Tests Strategy)](#9-استراتيجية-الاختبارات-المؤتمتة)
10. [نمط الكيانات ثنائية اللغة وإعدادات الموقع (Bilingual Translated-Entity Pattern)](#10-نمط-الكيانات-ثنائية-اللغة-وإعدادات-الموقع-bilingual-translated-entity-pattern)

---

## 1. معمارية النظام والأنماط البرمجية

تم بناء النظام وفق نمط **Clean Architecture (Onion Architecture)** لضمان فصل المسؤوليات، واستقلالية قواعد العمل (Business Logic) تماماً عن أي أطر عمل أو مكتبات خارجية.

```
       +---------------------------------------------+
       |                  Eleven.Api                 |
       |  (Controllers, Middleware, Program.cs, DI)  |
       +----------------------+----------------------+
                              |
       +----------------------v----------------------+
       |            Eleven.Infrastructure            |
       |  (EF Core, Identity, JWT, DB Configurations)|
       +----------------------+----------------------+
                              |
       +----------------------v----------------------+
       |             Eleven.Application              |
       |    (Commands, Queries, Handlers, DTOs,      |
       |      Validators, Service Interfaces)        |
       +----------------------+----------------------+
                              |
       +----------------------v----------------------+
       |                Eleven.Domain                |
       |  (Entities, Enums, Value Objects, Results)  |
       +---------------------------------------------+
```

### قواعد الاعتماديات الصارمة (Dependency Rules)
1. **`Eleven.Domain` (القلب)**:
   - **خالٍ تماماً من أي حزم أو مراجع خارجية** (Zero External Dependencies).
   - يحتوي على الكيانات (`Entities`)، الثوابت (`Permissions`, `Roles`)، والأنماط الأساسية (`Result<T>`, `PagedResult<T>`).
2. **`Eleven.Application`**:
   - يعتمد فقط على `Eleven.Domain`.
   - لا يحتوي على أي ارتباط بـ EF Core أو الـ SQL أو آلية التخزين؛ يتعامل فقط عبر واجهات برمجية (`Interfaces`).
3. **`Eleven.Infrastructure`**:
   - يحتوي على التنفيذ الفعلي للواجهات (`EF Core DbContext`, `IdentityService`, `JwtTokenService`, `AdminUserService`).
4. **`Eleven.Api`**:
   - طبقة العرض والواجهة الخارجية (Controllers).
   - **ممنوع منعاً باتاً احتواء الـ Controllers على أي منطق عمل (Business Logic)**؛ دور الـ Controller هو فقط تلقي الطلب واستدعاء الـ Handler وإرجاع الاستجابة عبر `HandleResult`.

---

## 2. قرارات الأداء والترخيص (ADR Decisions)

### أ. رفض MediatR واعتماد الـ Handlers المباشرة (ADR-003)
- **السبب التجاري**: حزمة MediatR الإصدار 12+ غيّرت ترخيصها إلى ترخيص تجاري مقيد للمشاريع الكبيرة.
- **سبب الأداء**: MediatR يضيف طبقة غير ضرورية من الـ Reflection وتخصيص الذاكرة (Allocations) لكل طلب.
- **الحل المعتمد**: تعريف أوامر واستعلامات واضحة (`ICommandHandler<TCommand, TResult>`, `IQueryHandler<TQuery, TResult>`) ويتم حقنها وتشغيلها بشكل مباشر وصريح (Type-safe, Direct Injected Handlers)، مما يوفر أقصى سرعة استجابة.

### ب. استخدام Mapperly بدلاً من AutoMapper
- **AutoMapper**: يعتمد على Reflection وقت التشغيل (Runtime)، مما يستهلك معالج وذاكرة ويجعل الأخطاء تظهر فقط أثناء التشغيل.
- **Mapperly**: مولّد كود وقت البناء (Source Generator) بترخيص Apache 2.0. يقوم بكتابة كود الـ Mapping بين الكيانات والـ DTOs أثناء الـ Compile، مما يجعل سرعته مطابقة تماماً للكود المكتوب باليد وبدون أي استهلاك للذاكرة أو الـ Reflection.

### ج. نمط النتيجة `Result<T>` بدلاً من رمي الاستثناءات (Exceptions)
- رمي الاستثناءات (`throw new Exception()`) في C# مكلف جداً في الأداء لأنه يقوم بجمع الـ Stack Trace بالكامل من نظام التشغيل.
- تم اعتماد نمط `Result<T>` لجميع حالات الفشل المتوقعة (مثل: كلمة المرور غير صحيحة، المستخدم غير موجود، الصلاحية مكررة).
- الـ Exceptions تقتصر فقط على الأخطاء غير المتوقعة (مثل: انقطاع قاعدة البيانات)، والتي يلتقطها وسيط `GlobalExceptionMiddleware` ليحولها إلى معيار RFC 7807 (`ProblemDetails`).

### د. التحقق من المدخلات عبر `FluentValidation`
- عزل منطق التحقق عن الـ Domain وعن الـ Controllers.
- كل Command و Query له Validator مستقل يتم تنفيذه آلياً قبل تشغيل الـ Handler.

---

## 3. منظومة المصادقة وإدارة الجلسات (Authentication & Identity)

### مسار المصادقة (Auth Endpoints Flow)
```mermaid
sequenceDiagram
    autonumber
    actor Client as العميل (SPA / Mobile)
    participant Auth as AuthController
    participant Identity as IdentityService
    participant Jwt as JwtTokenService
    participant DB as SQL Server

    Client->>Auth: POST /api/v1/auth/login (Email, Password)
    Auth->>Identity: AuthenticateAsync
    Identity->>DB: البحث عن المستخدم والتحقق من Lockout
    Identity->>Identity: التحقق من كلمة المرور المشفرة (PBKDF2)
    alt كلمة المرور صحيحة
        Identity->>Jwt: GenerateAccessToken + CreateRefreshToken
        Jwt-->>Identity: AccessToken (15m) + RefreshToken (7d)
        Identity->>DB: حفظ RefreshToken (SHA256 Hash) مع FamilyId
        Identity-->>Auth: Result.Success(AuthResponseDto)
        Auth-->>Client: 200 OK (AccessToken + RefreshToken)
    else فاشل
        Identity->>DB: زيادة FailedAccessCount (حظر بعد 5 محاولات)
        Identity-->>Auth: Result.Failure("Invalid credentials")
        Auth-->>Client: 400 Bad Request / 423 Locked
    end
```

### معايير الأمان المطبقة في الـ Auth:
1. **عمر التوكن (JWT Lifetime)**: 15 دقيقة فقط، مشفر بـ HMAC-SHA256. يحتوي على `sub`, `email`, `jti`, وأدوار المستخدم وصلاحياته.
2. **عمر توكن التجديد (Refresh Token)**: 7 أيام، مشفر بقيمة عشوائية غير قابلة للتخمين (Cryptographically Strong 64-byte Base64 string).
3. **التخزين المشفر للـ Refresh Token**: لا يتم تخزين التوكن كنص صريح في قاعدة البيانات؛ بل يتم تطبيق SHA-256 Hash عليه، بحيث إذا تم تسريب قاعدة البيانات، لا يمكن للمهاجم استخدام التوكنات لسرقة الجلسات.
4. **تأكيد البريد واستعادة كلمة المرور**:
   - `ConfirmEmail`: استخدام توكنات مشفرة وموقعة من ASP.NET Core Identity.
   - `ForgotPassword` / `ResetPassword`: إرسال رابط فريد صالح للاستخدام لمرة واحدة فقط ومحدد بوقت زمني.
5. **حماية القوة الغاشمة (Brute Force Protection)**:
   - تفعيل `Lockout`: 5 محاولات دخول فاشلة ينتج عنها تجميد الحساب آلياً لمدة 15 دقيقة.
   - `RateLimiter`: حظر أي IP يتجاوز 5 طلبات في الدقيقة على مسارات الـ Auth.

---

## 4. شرح تفصيلي ومبسط لتقنية الـ Family ID (Token Family & Reuse Detection)

تعد تقنية **Token Family Reuse Detection** من أهم معايير الأمان العالمية (وفق توصيات **OAuth 2.0 Threat Model BCP** و **RFC 6819**).

### ما هي المشكلة التي تحلها هذه التقنية؟
في الأنظمة التقليدية:
- العميل يأخذ `AccessToken` مدته قصيرة (مثلاً 15 دقيقة) و `RefreshToken` مدته طويلة (مثلاً 7 أيام).
- كل ما ينتهي الـ AccessToken، العميل يرسل الـ RefreshToken للـ Backend ليأخذ AccessToken جديد.
- **الخطر الأمني الكبير**: لو مهاجم (Hacker) سرق الـ RefreshToken عن طريق تسريب من المتصفح أو Network Sniffing، المهاجم يقدر يجدد التوكن باستمرار ويفضل مخترق الحساب للأبد دون أن يعلم المستخدم الشرعي!

### كيف تحل تقنية التدوير (Refresh Token Rotation) مع الـ Family ID هذه الكارثة؟

1. **مفهوم التدوير (Rotation)**:
   - كلما طلبت تجديد التوكن، الـ RefreshToken القديم **يموت فوراً (Invalidated)** ويخرج لك RefreshToken جديد تماماً.

2. **مفهوم عائلة التوكن (Token Family)**:
   - عندما يسجل المستخدم دخوله، النظام ينشئ جلسة جديدة ويعطيها رقم عائلة فريد: `FamilyId = Guid.NewGuid()`.
   - كل عملية تجديد ناجحة تنتج توكناً جديداً ينتمي إلى **نفس العائلة (`FamilyId`)**.

3. **سيناريو كشف الاختراق (Reuse Detection)**:
   دعنا نتخيل السيناريو الواقعي التالي:
   - **الخطوة 1**: المستخدم الشرعي معه `RefreshToken_1` (من عائلة `Family_A`).
   - **الخطوة 2**: مهاجم استطاع سرقة نسخة من `RefreshToken_1`.
   - **الخطوة 3**: المستخدم الشرعي انتهى الـ AccessToken بتاعه، فأرسل `RefreshToken_1` للـ Server.
   - **الخطوة 4**: الـ Server استجاب للمستخدم الشرعي:
     - أبطل `RefreshToken_1` (جعل حالته `IsRevoked = true`).
     - أصدر للمستخدم الشرعي `RefreshToken_2` الجديد (التابع لنفس العائلة `Family_A`).
   - **الخطوة 5 (لحظة الهجوم)**: بعد قليل، حاول المهاجم استخدام التوكن الذي سرقه `RefreshToken_1`!
   - **الخطوة 6 (رد فعل النظام الذكي)**:
     - الـ Server يرى طلباً بـ `RefreshToken_1` ويجد في قاعدة البيانات أن هذا التوكن **مبطل ومستخدم من قبل (`IsRevoked == true`)**!
     - هنا يدرك النظام فوراً: **"يوجد اختراق! هناك طرفان يحاولان استخدام نفس التوكن!"**
     - رد الفعل الفوري والحاسم:
       النظام يقوم فوراً بعمل استعلام لقاعدة البيانات:
       ```sql
       UPDATE RefreshTokens 
       SET IsRevoked = 1, RevokedAt = GETUTCDATE() 
       WHERE FamilyId = @FamilyId;
       ```
       يقوم بإلغاء وإحراق **كل التوكنات التي تنتمي لنفس الـ `FamilyId`** (بما فيها `RefreshToken_2` الموجود مع المستخدم الشرعي).
     - يتم رفض طلب المهاجم وإرجاع `401 Unauthorized`.
     - في المرة القادمة التي يحاول فيها المستخدم الشرعي التجديد بـ `RefreshToken_2` سيجد أنه مبطل أيضاً، فيطلب منه النظام إعادة تسجيل الدخول بكلمة المرور من جديد.

```mermaid
sequenceDiagram
    autonumber
    participant Legitimate as المستخدم الشرعي
    participant Hacker as المخترق
    participant Server as الخادم (API)
    participant DB as قاعدة البيانات

    Note over Legitimate,DB: المستخدم سجل دخوله ومعه RefreshToken_1 (عائلة A)
    Hacker->>Legitimate: سرقة نسخة من RefreshToken_1
    Legitimate->>Server: تجديد الجلسة بـ RefreshToken_1
    Server->>DB: إبطال RefreshToken_1 وإنشاء RefreshToken_2 (عائلة A)
    Server-->>Legitimate: تم التجديد (معك RefreshToken_2)

    Note over Hacker,Server: المهاجم يحاول استخدام RefreshToken_1 المسروق!
    Hacker->>Server: طلب تجديد بـ RefreshToken_1
    Server->>DB: فحص RefreshToken_1 -> (مبطل ومستخدم مسبقاً!)
    Note over Server,DB: إنذار أمني: كشف إعادة استخدام التوكن (Token Reuse Detected)!
    Server->>DB: إبطال كافة توكنات العائلة A فوراً!
    Server-->>Hacker: 401 Unauthorized (فشل الهجوم)

    Note over Legitimate,Server: حتى لو حاول المستخدم أو المهاجم استخدام RefreshToken_2، تم إبطاله لحماية الحساب
```

**النتيجة**: المهاجم تم طرده فوراً، والحساب تمت حمايته من الاستغلال الخفي الطويل الأمد.

---

## 5. منظومة الصلاحيات الديناميكية (Dynamic RBAC)

بدلاً من الاعتماد على فحص الأدوار الثابتة في الكود (`[Authorize(Roles = "Admin")]`)، يعتمد نظام الأكاديمية على **الصلاحيات الدقيقة (Fine-Grained Permissions)**.

### ميزات النظام:
1. **32 صلاحية دقيقة**: مقسمة حسب الوحدات (`users.read`, `users.write`, `roles.manage`, `courses.read`, إلخ).
2. **استقلالية الصلاحيات عن الكود**: يتم تخزين الصلاحيات وربطها بالأدوار داخل جدول `RolePermissions` في قاعدة البيانات. يمكن للإدارة إنشاء دور جديد (مثل `AssistantInstructor`) وتحديد صلاحياته من لوحة التحكم مباشرة دون تعديل سطر كود واحد أو إعادة تشغيل السيرفر.
3. **التحقق السلس عبر الوسوم**:
   ```csharp
   [HttpGet]
   [HasPermission(Permissions.UsersRead)]
   public async Task<IActionResult> GetUsers(...)
   ```

### مكونات محرك الصلاحيات (Authorization Engine Architecture):
- [`HasPermissionAttribute`](file:///d:/projects/Eleven_Academy/src/Eleven.Infrastructure/Authorization/HasPermissionAttribute.cs): وسم يحدد كود الصلاحية المطلوبة لكل نقطة نهاية.
- [`PermissionPolicyProvider`](file:///d:/projects/Eleven_Academy/src/Eleven.Infrastructure/Authorization/PermissionPolicyProvider.cs): يقوم بإنشاء Authorization Policy ديناميكياً أثناء الطلب إذا كانت السياسة تمثل كود صلاحية.
- [`PermissionAuthorizationRequirement`](file:///d:/projects/Eleven_Academy/src/Eleven.Infrastructure/Authorization/PermissionAuthorizationRequirement.cs): يحمل كود الصلاحية المطلوب فحصها.
- [`PermissionAuthorizationHandler`](file:///d:/projects/Eleven_Academy/src/Eleven.Infrastructure/Authorization/PermissionAuthorizationHandler.cs):
  - يفحص أولاً: هل المستخدم يحمل دور `SuperAdmin`؟ إذا نعم، **يتم منحه الوصول فوراً** (SuperAdmin Bypass) لتجنب فحص 32 صلاحية فردية.
  - إذا لم يكن SuperAdmin: يفحص الـ Claims للبحث عن claim باسم `permission` مطابق للكود المطلوب.

---

## 6. لوحة تحكم الإدارة وحماية القفل الذاتي (Admin Management & Lockout Protection)

تم توفير وحدتين تحكم متكاملتين للإدارة:

### أ. إدارة المستخدمين ([`AdminUsersController`](file:///d:/projects/Eleven_Academy/src/Eleven.Api/Controllers/AdminUsersController.cs))
- استعراض المستخدمين مع الفلترة والترقيم: `GET /api/v1/admin/users?search=ahmed&role=Instructor&page=1&pageSize=10`
- تفاصيل المستخدم: `GET /api/v1/admin/users/{id}`
- إنشاء مستخدم جديد وتعيين كلمة مرور وأدوار له: `POST /api/v1/admin/users`
- تعديل بيانات المستخدم: `PUT /api/v1/admin/users/{id}`
- الحذف المنطقي الناعم: `DELETE /api/v1/admin/users/{id}`
- التفعيل والتعطيل: `PATCH /api/v1/admin/users/{id}/status`
- تعديل الأدوار: `PUT /api/v1/admin/users/{id}/roles`

### ب. ميزة الأمان الحرجة: حماية القفل الذاتي (SuperAdmin Lockout Prevention)
لمنع حدوث خطأ كارثي قد يؤدي إلى قفل النظام بالكامل في حال قام المشرف بحذف نفسه أو تعطيل حسابه:
- داخل [`AdminUserService.cs`](file:///d:/projects/Eleven_Academy/src/Eleven.Infrastructure/Services/AdminUserService.cs)، تم تطبيق فحص برمجي صارم:
  - عند محاولة **حذف** أو **تعطيل** أو **سحب دور SuperAdmin** من مستخدم:
    يقوم النظام بفحص عدد المشرفين النشطين المتبقين في النظام:
    ```csharp
    var superAdminCount = (await _userManager.GetUsersInRoleAsync(Roles.SuperAdmin))
        .Count(u => !u.IsDeleted && u.IsActive);
    ```
  - إذا كان هذا المستخدم هو **آخر SuperAdmin نشط**، يرفض النظام العملية فوراً ويعيد رسالة خطأ صريحة:
    `"Cannot deactivate/delete the last active SuperAdmin."`

### ج. إدارة الأدوار والصلاحيات ([`AdminRolesController`](file:///d:/projects/Eleven_Academy/src/Eleven.Api/Controllers/AdminRolesController.cs))
- استعراض الأدوار وصلاحياتها: `GET /api/v1/admin/roles`
- إنشاء دور مخصص وربط قائمة صلاحيات به: `POST /api/v1/admin/roles`
- تعديل الدور وصلاحياته: `PUT /api/v1/admin/roles/{id}`
- حذف الدور: `DELETE /api/v1/admin/roles/{id}`
  - **حماية أدوار النظام (System Role Guard)**: الأدوار الأساسية (`SuperAdmin`, `Admin`, `Instructor`, `Student`) تم وسمها بـ `IsSystem = true`. يحظر النظام بشكل قاطع حذف أي دور نظامي.
- دليل الصلاحيات: `GET /api/v1/admin/permissions`

---

## 7. مغذي البيانات المبدئية (Database Seeder) ومعالجة التزامن

يقوم كلاس [`DbSeeder.cs`](file:///d:/projects/Eleven_Academy/src/Eleven.Infrastructure/Persistence/DbSeeder.cs) بالعمل تلقائياً عند تشغيل التطبيق ليضمن جاهزية النظام للعمل مباشرة:

1. **زرع الصلاحيات**: فحص قائمة الـ 32 صلاحية المحددة في `Permissions.All`؛ إضافة الصلاحيات غير الموجودة في جدول `Permissions`.
2. **زرع الأدوار**: إنشاء الأدوار الأربعة (`SuperAdmin`, `Admin`, `Instructor`, `Student`) مع تحديد `IsSystem = true`.
3. **مصفوفة الصلاحيات**:
   - `SuperAdmin`: يملك كل الصلاحيات.
   - `Admin`: صلاحيات إدارة الطلاب والمحتوى والدورات باستثناء إدارة المشرفين.
   - `Instructor`: صلاحيات قراءة المقررات والحضور والتقييمات الخاصة به.
   - `Student`: صلاحيات قراءة المواد المسجل بها وتسليم الواجبات.
4. **حساب المشرف الأولي (Default SuperAdmin)**: إنشاء حساب بصلاحيات كاملة إذا لم يكن هناك أي حساب للمشرف الرئيسي بعد.
5. **معالجة مشاكل التزامن (Concurrency Handling)**:
   - تم استخدام `SemaphoreSlim` داخلياً مع `try / catch (DbUpdateException)`، بحيث عند تشغيل عدة سيرفرات أو عدة حاويات اختبارية (Testcontainers) بالتوازي، لا يحدث تصادم أو خطأ `Duplicate Key Exception`.

---

## 8. إصلاح ترجمة الفلتر العام للحذف الناعم في EF Core 10

### المشكلة التقنية السابقة:
في [`ElevenDbContext.cs`](file:///d:/projects/Eleven_Academy/src/Eleven.Infrastructure/Persistence/ElevenDbContext.cs)، كان الفلتر العام للـ `ISoftDeletable` يستدعي `Expression.Invoke`:
```csharp
// الكود القديم غير المتوافق مع EF Core 10 SQL Translator:
var body = Expression.Invoke(filterExpression, parameter);
```
أدى ذلك إلى فشل ترجمة استعلامات LINQ إلى SQL مع الخطأ الشهير:
`System.InvalidOperationException: The LINQ expression 'DbSet<ApplicationUser>().Where(a => Invoke(e => !(e.IsDeleted), a))' could not be translated.`

### الحل المعتمد والمحسّن:
استخدام `ReplacingExpressionVisitor` الرسمي من EF Core:
```csharp
private static LambdaExpression ConvertFilterExpression<TInterface>(
    Expression<Func<TInterface, bool>> filterExpression,
    Type entityType)
{
    var parameter = Expression.Parameter(entityType);
    var body = ReplacingExpressionVisitor.Replace(
        filterExpression.Parameters.Single(),
        parameter,
        filterExpression.Body);
    return Expression.Lambda(body, parameter);
}
```
**النتيجة**: تحويل تعبير الـ LINQ مباشرة وبشكل أصلي (Native Expression Tree) إلى استعلام SQL خالص `WHERE [IsDeleted] = 0` يترجم وينفذ مباشرة على SQL Server بأعلى كفاءة.

---

## 9. استراتيجية الاختبارات المؤتمتة (Automated Tests Strategy)

يحتوي الحل على حزمة اختبارات مؤتمتة متكاملة تضم **76 اختباراً ناجحاً بنسبة 100%**:

| مشروع الاختبار | نوع الاختبارات | عدد الاختبارات | الغرض والتحقق |
|---|---|---|---|
| `Eleven.Domain.Tests` | Unit Tests | 20 | التحقق من منطق الـ `Result<T>` والكيانات النقية ودوال امتداد الترجمة ومصفوفات النتائج المقسمة. |
| `Eleven.Application.Tests` | Unit & Validator Tests | 71 | اختبار جميع الـ Handlers والـ Validators لجميع العمليات والتحقق الإلزامي من الترجمة العربية وخيارات الإنجليزية. |
| `Eleven.Api.IntegrationTests` | Integration Tests | 69 | تشغيل قاعدة بيانات واختبار مسارات الحماية والصلاحيات وتخزين الملفات وترجمة إعدادات الموقع ونقاط النهاية العامة والإدارية. |

**المجموع الإجمالي:** **160 اختباراً مؤتمتاً ناجحاً بنسبة 100% وبدون أي تحذيرات (0 Warnings, 0 Errors)**.

---

## 10. نمط الكيانات ثنائية اللغة وإعدادات الموقع (Bilingual Translated-Entity Pattern)

تم اعتماد وتثبيت نمط تصميمي موحد ومستدام لإدارة المحتوى ثنائي اللغة (Bilingual Entities: Arabic / English) في مهمة إعدادات الموقع (`SiteSetting`)، والذي يُعد **النمط الإرشادي الملزم** لجميع المهام والكيانات المترجمة القادمة مثل معرض الصور والآراء (`Gallery` / `Testimonials`) والأسئلة الشائعة (`FAQ`).

### أ. هيكل الكيانات في طبقة الدومين (Domain Entities Structure)
1. **الكيان الرئيسي (`Parent Entity`)**:
   - يحتوي على المعرّف الأساسي (`Id`)، والحقول الثابتة غير القابلة للترجمة (مثل `Key`, `ValueType`, `IsPublic`, `Order`, `CreatedAt`).
   - يحتوي على علاقة المجموعة مع جدول الترجمات:
     ```csharp
     public ICollection<SiteSettingTranslation> Translations { get; set; } = new List<SiteSettingTranslation>();
     ```
2. **كيان الترجمة (`Translation Entity`)**:
   - ينفذ واجهة الدومين الموحدة `ITranslation` لضمان التوافق مع دوال الامتداد:
     ```csharp
     public class SiteSettingTranslation : ITranslation
     {
         public Guid Id { get; set; }
         public Guid SiteSettingId { get; set; }
         public SiteSetting SiteSetting { get; set; } = null!;
         public string LanguageCode { get; set; } = null!; // "ar" or "en"
         public string Value { get; set; } = null!;
     }
     ```

### ب. تكوين قاعدة البيانات (EF Core Mapping & Indexing)
- إنشاء فهرس فريد مركب يمنع تكرار نفس لغة الترجمة لنفس السجل:
  ```csharp
  builder.HasIndex(t => new { t.SiteSettingId, t.LanguageCode }).IsUnique();
  builder.HasOne(t => t.SiteSetting)
         .WithMany(s => s.Translations)
         .HasForeignKey(t => t.SiteSettingId)
         .OnDelete(DeleteBehavior.Cascade);
  ```

### ج. سلسلة الإرجاع التلقائي (Fallback Resolution Chain)
عند استرجاع المحتوى للمستخدمين عبر الواجهة العامة:
1. قراءة اللغة النشطة عبر `ILanguageContext.Language` (المستخلصة وفق الأولوية: `?lang=` -> `Accept-Language` -> الافتراضي `ar`).
2. استدعاء دالة الامتداد `Translations.GetTranslation(lang)`:
   - اللغة المطلوبة أولاً (`lang`).
   - في حال عدم توفرها -> الرجوع التلقائي إلى العربية (`ar`).
   - في حال عدم توفرها -> أول ترجمة متوفرة في السجل.
   - في حال الفراغ -> إرجاع `null` أو القيمة الافتراضية للكيان.

### د. قواعد التحقق وقنوات الإدارة (Admin Validation & Fallback Rules)
- في شاشات الإدارة (`/api/v1/admin/site-settings`):
  - **اللغة العربية إجبارية** في كل عملية إضافة أو تعديل (`FluentValidation` يرفض حفظ أي سجل لا يحتوي على ترجمة عربية غير فارغة).
  - **اللغة الإنجليزية اختيارية**: في حال لم يقم المشرف بإدخال النص الإنجليزي، يقوم السيرفس تلقائياً بتعيين القيمة الإنجليزية مساوية للنص العربي (`Fallback English to Arabic`) لضمان عدم حدوث فراغات نصية في الواجهات.

---

> **خلاصة جاهزية النظام**:
> تم الانتهاء بنجاح تام من مرحلة الهوية والصلاحيات والمحتوى ثنائي اللغة وإعدادات الموقع (M1 + Bilingual Foundation + Site Settings). البنية التحتية البرمجية آمنة ومختبرة ومحمية من الثغرات، وقاعدة الكود مهيأة بالكامل للانتقال إلى **المرحلة التالية**.

