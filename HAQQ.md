# Haqq Tilawatih داخل IslamiApi

## اللي اتضاف
- **schema `haqq`** في نفس الـ database: 22 جدول من 5.7 + جدولين مساعدين (`device_link_code` و`password_reset_code`).
  الإنشاء في `src/Haqq/Sql/haqq_schema.sql` (idempotent) وبيتنفذ تلقائيًا عند تشغيل التطبيق.
- **اليوزرز:** مفيش جدول users جديد. `user_id` بيشاور على `public.customers`، و`lesson.admin_id` على `public.admins`.
  JWT والـ roles (`customer` / `admin`) هما هما.
- **أول تشغيل** بينسخ الداتا من جداول الـ seeder القديمة في `public` (`surah`, `ayah`, `ayah_word`...) لـ `haqq.*`، لو موجودة وجداول haqq فاضية.
  بعد ما تتأكد إن كله اتنسخ، امسح جداول `public` دي (وجدول `users` بتاع الـ seeder).
- `Program.cs` بقى بيستخدم `HaqqInstaller` بدل `EnsureCreated`، لأن EnsureCreated مابيعملش حاجة لو الـ database فيها جداول.

## الـ Endpoints (كلها `customer` إلا المذكور)
| UC | Endpoint |
|---|---|
| 03 | `POST /api/auth/forgot-password`, `POST /api/auth/reset-password` (بدون login، كود بالإيميل) ، التغيير: `/api/auth/change-password` موجود |
| 04/05 | `GET /api/quran/surahs`, `/surahs/{id}/ayahs`, `/ayahs/{id}`, `/ayahs/{id}/audio?reciterId=`, `/reciters` |
| 06 | `GET /api/lessons`, `/lessons/{id}`, `/lessons/{id}/learning-content`, `/lessons/{id}/test-content`, `POST /lessons/{id}/complete` |
| 08 | `POST /lessons/{id}/attempts`, `POST /attempts/{id}/recording` (multipart `file`), `POST /attempts/{id}/analyze`, `GET /attempts/{id}/results`, `POST /attempts/{id}/submit` |
| 09/13 | `POST/GET /api/memorisation/goals`, `PUT/DELETE /goals/{id}`, `GET /goals/{id}/content`, `/goals/{id}/progress`, `POST /goals/{id}/recording`, `POST /memorisation/attempts/{id}/analyze` |
| 10 | `GET /api/revision-plan` |
| 11 | `GET /api/mistakes` |
| 12 | `GET /api/dashboard` |
| 14 | `PUT /api/profile` |
| 18 | `POST /api/devices/link-code`, `POST /api/devices/link` (بدون login)، `GET /api/devices` |
| 16/17 (admin) | `GET /api/admin/users`, `PUT /users/{id}/active`, `DELETE /users/{id}`, `POST/PUT/DELETE /lessons`, `PUT /lessons/{id}/learning-content`, `/test-content`, `PUT /ayahs/{id}/audio/{reciterId}` |
| 15 | الموجود: `/api/auth/logout` |

الـ Daily job (SRS 2.1.7): بيمسح تسجيلات أقدم من 30 يوم، وينهي الأهداف المتأخرة (`expired`)، وينشئ مهام المراجعة للأهداف المكتملة.

## لازم تظبطه
- **خدمة الـ AI مش موجودة.** حط عنوانها في `Haqq:Ai:Url`. الـ API بيبعتلها `audio` و`referenceText` (multipart)
  وبيستنى JSON: `{ "accuracy": 92.5, "transcript": "...", "errors": [{ "wordId":1, "ayahId":2, "lessonId":10, "word":"..", "errorType":"..", "expected":"..", "actual":"..", "feedback":".." }] }`.
  من غيرها `analyze` بيرجع 503 والمحاولة تتعلّم failed (ينفع تعيدها بدون تسجيل جديد). مفيش نتائج وهمية.
  في التسميع لازم `ayahId` في كل خطأ، وإلا الطلب بيتعلّم failed.
- **حد النجاح** `Haqq:PassAccuracy` = 80 (افتراضي من عندي، الـ SRS مش محدده).
- **الإيميل (SMTP)** للـ forgot-password: ظبط `Smtp:*`. في Development بيطبع الكود في الـ log.
- **SRS بيقول** الـ register بـ username وأسئلة أمان، والباك الحالي بإيميل. سيبته زي ما هو، ومحتاج قرار منكم.
  والـ forgot-password هنا بكود إيميل بدل أسئلة الأمان لنفس السبب.
- **التسجيلات** بتتخزن على الـ disk في `recordings/` (أو `Haqq:RecordingsPath`) ومفيش endpoint بيرجعها (الأدمن مايسمعهاش).
  لو هتنشر على Docker/Render، اعمل volume وإلا هتضيع.
- **تسجيل الأدمن بـ `@admin`** اتقفل (`Auth:AllowAdminRegistration=false`) لأن SRS بيقول الأدمن بيتعمل من الفريق. الأدمن بيتعمل من `Haqq:Admin:*` عند أول تشغيل.
- **ماتعملش**: 3D مخارج الحروف (UC-07) مالوش جداول ولا endpoints في الـ SRS.
- **الأمان:** appsettings فيها connection string بباسورد. انقله لـ environment variables قبل ما ترفعه على GitHub، وغيّر `Jwt:Secret`.

## إضافات: R2 وRedis وSentry وإعادة المحاولة

كلها بتتظبط من `appsettings.json`، ولو فاضية الكود بيشتغل زي الأول:

| الإعداد | الأثر |
| --- | --- |
| `Haqq:R2:AccountId / AccessKeyId / SecretAccessKey / Bucket` | التسجيلات بتترفع على Cloudflare R2. الفولدر المحلي بيفضل نسخة مؤقتة لإرسال الملف لخدمة الـ AI، والـ daily job بيمسح التسجيلات الأقدم من 30 يوم من R2 كمان |
| `Redis:Connection` | كاش لـ surahs وreciters وقايمة lessons (الدروس بتتمسح من الكاش لما الأدمن يضيف أو يعدل أو يمسح درس). لو فاضي بيستخدم ذاكرة السيرفر |
| `Sentry:Dsn` | تسجيل الأخطاء في Sentry. لو فاضي Sentry مقفول |
| `Haqq:Ai:Retries` | عدد إعادة المحاولة لو خدمة الـ AI فشلت (شبكة أو 5xx أو timeout). الافتراضي 2، وبينتظر ثانية ثم ثانيتين |

**الـ CDN**: ده إعداد في Cloudflare (DNS proxy) مش كود. ومعظم الـ endpoints محتاجة تسجيل دخول، فالـ CDN مش هيكاشيها غير لو قررتوا تفتحوا endpoints القرآن من غير login.

**مش متجرب**: الكود ده ما اتعملش له build ولا تشغيل (الـ sandbox مفيهوش .NET 10 ولا NuGet). شغّل `dotnet build` الأول وقولي أي error.
