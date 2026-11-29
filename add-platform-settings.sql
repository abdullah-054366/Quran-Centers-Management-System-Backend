-- إعدادات المنصّة: صف واحد يسري على كل المراكز. آمن لإعادة التشغيل.
BEGIN;

CREATE TABLE IF NOT EXISTS "PlatformSettings" (
    "PlatformSettingId" integer PRIMARY KEY,
    "Calendar"          varchar(20)  NOT NULL DEFAULT 'gregorian',
    "UpdatedAt"         timestamp    NOT NULL DEFAULT (now() AT TIME ZONE 'utc')
);

-- الصف الوحيد؛ وجوده يبسّط القراءة فلا تحتاج الشيفرة حالة «لا إعدادات».
INSERT INTO "PlatformSettings" ("PlatformSettingId", "Calendar")
VALUES (1, 'gregorian')
ON CONFLICT ("PlatformSettingId") DO NOTHING;

COMMIT;
