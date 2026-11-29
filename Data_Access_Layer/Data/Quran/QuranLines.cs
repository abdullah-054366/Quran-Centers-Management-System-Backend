using System.Reflection;
using System.Text.Json;

namespace Data_Access_Layer.Data.Quran;

/// <summary>
/// حساب مقدار التسميع بالأسطر والصفحات (مصحف المدينة، 15 سطراً).
///
/// البيانات نسخة من src/data/ayahLines.json في الواجهة، والملفان يُولَّدان من
/// السكربت نفسه (scripts/build-quran-lines.mjs). عند تحديث أحدهما يُحدَّث الآخر،
/// وإلا اختلف حساب الخادم عن حساب الشاشة.
///
/// لكل آية موضع بداية ونهاية على محور أسطر متصل عبر المصحف كله، فمقدار القراءة
/// = نهاية آخر آية − بداية أول آية، ويشمل الكسور داخل السطر.
/// </summary>
public static class QuranLines
{
    public const double LinesPerPage = 15d;

    private sealed class LinesFile
    {
        public int[] SurahOffset { get; set; } = [];
        public double[] Pos { get; set; } = [];
    }

    private static readonly Lazy<LinesFile> Data = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    private static LinesFile Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(item => item.EndsWith("ayahLines.json", StringComparison.Ordinal));

        if (name is null)
            return new LinesFile();

        using var stream = assembly.GetManifestResourceStream(name);
        if (stream is null)
            return new LinesFile();

        return JsonSerializer.Deserialize<LinesFile>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? new LinesFile();
    }

    private static bool TryAyahIndex(int surah, int ayah, out int index)
    {
        index = 0;
        var data = Data.Value;
        if (surah < 1 || surah >= data.SurahOffset.Length) return false;

        var first = data.SurahOffset[surah - 1];
        var next = data.SurahOffset[surah];
        if (ayah < 1 || ayah > next - first) return false;

        index = first + ayah - 1;
        return true;
    }

    /// <summary>عدد الأسطر بين آيتين شاملتين، أو 0 إن كان المدى غير صالح.</summary>
    public static double LinesBetween(int fromSurah, int fromAyah, int toSurah, int toAyah)
    {
        var data = Data.Value;
        if (data.Pos.Length == 0) return 0;

        if (!TryAyahIndex(fromSurah, fromAyah, out var a) || !TryAyahIndex(toSurah, toAyah, out var b))
            return 0;

        var start = data.Pos[a * 2];
        var end = data.Pos[b * 2 + 1];
        var lines = end - start;

        // مدى مقلوب أو فارغ: لا نُرجع رقماً سالباً يفسد مجموع الطالب
        return lines > 0 ? lines : 0;
    }

    public static double ToPages(double lines) => lines / LinesPerPage;
}
