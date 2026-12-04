-- تقويم المركز (هجري/ميلادي). NULL = يتبع تقويم المنصّة. آمن لإعادة التشغيل.
-- شغّله على قاعدة البيانات قبل نشر الخادم الجديد.
BEGIN;

ALTER TABLE "CenterSettings"
    ADD COLUMN IF NOT EXISTS "Calendar" character varying(20) NULL;

COMMIT;
