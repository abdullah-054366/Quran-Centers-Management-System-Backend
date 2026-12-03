-- اتجاه الحفظ في الخطة. آمن لإعادة التشغيل.
-- false = تصاعدي على ترتيب المصحف (السلوك القائم، فلا تتغيّر أرقام خطة موجودة).
-- true  = تنازلي: يبدأ الطالب من آخر النطاق صعوداً، كحلقات جزء عمّ.
BEGIN;

ALTER TABLE "MemorizationPlans"
    ADD COLUMN IF NOT EXISTS "IsDescending" boolean NOT NULL DEFAULT false;

COMMIT;
