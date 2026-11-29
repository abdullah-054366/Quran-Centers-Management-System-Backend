-- عمود مفتاح لوحة أفضل خمسة طلاب. آمن لإعادة التشغيل.
BEGIN;

ALTER TABLE "CenterSettings"
    ADD COLUMN IF NOT EXISTS "LeaderboardEnabled" boolean NOT NULL DEFAULT true;

COMMIT;
