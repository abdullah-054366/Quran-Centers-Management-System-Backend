-- أيام انعقاد الحلقة. تبدأ من افتراض المركز إن وُجد، وإلا الأحد..الخميس.
-- آمن لإعادة التشغيل.
BEGIN;

ALTER TABLE "Halaqat"
    ADD COLUMN IF NOT EXISTS "Days" varchar(20) NOT NULL DEFAULT '0,1,2,3,4';

-- الحلقات القائمة ترث أيام مركزها، فلا يتغيّر سلوك مركز ضبط أيامه سابقاً.
UPDATE "Halaqat" h
SET "Days" = s."DefaultDays"
FROM "CenterSettings" s
WHERE s."CenterId" = h."CenterId"
  AND s."DefaultDays" IS NOT NULL
  AND s."DefaultDays" <> ''
  AND h."Days" = '0,1,2,3,4';

COMMIT;
