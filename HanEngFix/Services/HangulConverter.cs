using System.Text;

namespace HanEngFix.Services;

/// <summary>변환 방향.</summary>
public enum ConversionDirection
{
    /// <summary>입력의 한글/영문 비율로 자동 판단</summary>
    Auto,
    /// <summary>영타로 잘못 친 글자를 한글로</summary>
    EnglishToKorean,
    /// <summary>한글로 잘못 친 글자를 영문으로</summary>
    KoreanToEnglish
}

/// <summary>변환 결과. 변환문, 화면에 보여줄 방향 라벨, 원문과 달라졌는지 여부, 실제 적용된 방향.</summary>
public readonly record struct ConversionResult(
    string ConvertedText,
    string DirectionLabel,
    bool Changed,
    ConversionDirection Direction = ConversionDirection.Auto);

/// <summary>
/// 표준 두벌식 자판 기준 한영 오타 상호 변환 엔진 (100% 오프라인).
/// </summary>
public static class HangulConverter
{
    #region 자모 / 자판 매핑 테이블

    // 초성 19개 (유니코드 0xAC00 조합 순서)
    private static readonly char[] Choseong =
    {
        'ㄱ', 'ㄲ', 'ㄴ', 'ㄷ', 'ㄸ', 'ㄹ', 'ㅁ', 'ㅂ', 'ㅃ', 'ㅅ',
        'ㅆ', 'ㅇ', 'ㅈ', 'ㅉ', 'ㅊ', 'ㅋ', 'ㅌ', 'ㅍ', 'ㅎ'
    };

    // 중성 21개
    private static readonly char[] Jungseong =
    {
        'ㅏ', 'ㅐ', 'ㅑ', 'ㅒ', 'ㅓ', 'ㅔ', 'ㅕ', 'ㅖ', 'ㅗ', 'ㅘ',
        'ㅙ', 'ㅚ', 'ㅛ', 'ㅜ', 'ㅝ', 'ㅞ', 'ㅟ', 'ㅠ', 'ㅡ', 'ㅢ', 'ㅣ'
    };

    // 종성 28개 (0번은 받침 없음)
    private static readonly char[] Jongseong =
    {
        '\0', 'ㄱ', 'ㄲ', 'ㄳ', 'ㄴ', 'ㄵ', 'ㄶ', 'ㄷ', 'ㄹ', 'ㄺ',
        'ㄻ', 'ㄼ', 'ㄽ', 'ㄾ', 'ㄿ', 'ㅀ', 'ㅁ', 'ㅂ', 'ㅄ', 'ㅅ',
        'ㅆ', 'ㅇ', 'ㅈ', 'ㅊ', 'ㅋ', 'ㅌ', 'ㅍ', 'ㅎ'
    };

    // 영문 키 -> 두벌식 자모
    private static readonly Dictionary<char, char> EngToJamo = new()
    {
        ['r'] = 'ㄱ', ['R'] = 'ㄲ',
        ['s'] = 'ㄴ', ['S'] = 'ㄴ',
        ['e'] = 'ㄷ', ['E'] = 'ㄸ',
        ['f'] = 'ㄹ', ['F'] = 'ㄹ',
        ['a'] = 'ㅁ', ['A'] = 'ㅁ',
        ['q'] = 'ㅂ', ['Q'] = 'ㅃ',
        ['t'] = 'ㅅ', ['T'] = 'ㅆ',
        ['d'] = 'ㅇ', ['D'] = 'ㅇ',
        ['w'] = 'ㅈ', ['W'] = 'ㅉ',
        ['c'] = 'ㅊ', ['C'] = 'ㅊ',
        ['z'] = 'ㅋ', ['Z'] = 'ㅋ',
        ['x'] = 'ㅌ', ['X'] = 'ㅌ',
        ['v'] = 'ㅍ', ['V'] = 'ㅍ',
        ['g'] = 'ㅎ', ['G'] = 'ㅎ',

        ['k'] = 'ㅏ', ['K'] = 'ㅏ',
        ['o'] = 'ㅐ', ['O'] = 'ㅒ',
        ['i'] = 'ㅑ', ['I'] = 'ㅑ',
        ['j'] = 'ㅓ', ['J'] = 'ㅓ',
        ['p'] = 'ㅔ', ['P'] = 'ㅖ',
        ['u'] = 'ㅕ', ['U'] = 'ㅕ',
        ['h'] = 'ㅗ', ['H'] = 'ㅗ',
        ['y'] = 'ㅛ', ['Y'] = 'ㅛ',
        ['n'] = 'ㅜ', ['N'] = 'ㅜ',
        ['b'] = 'ㅠ', ['B'] = 'ㅠ',
        ['m'] = 'ㅡ', ['M'] = 'ㅡ',
        ['l'] = 'ㅣ', ['L'] = 'ㅣ'
    };

    // 자모 -> 영문 키 (복모음/겹받침 포함)
    private static readonly Dictionary<char, string> JamoToEng = new()
    {
        ['ㄱ'] = "r", ['ㄲ'] = "R", ['ㄳ'] = "rt",
        ['ㄴ'] = "s", ['ㄵ'] = "sw", ['ㄶ'] = "sg",
        ['ㄷ'] = "e", ['ㄸ'] = "E",
        ['ㄹ'] = "f", ['ㄺ'] = "fr", ['ㄻ'] = "fa", ['ㄼ'] = "fq",
        ['ㄽ'] = "ft", ['ㄾ'] = "fx", ['ㄿ'] = "fv", ['ㅀ'] = "fg",
        ['ㅁ'] = "a",
        ['ㅂ'] = "q", ['ㅃ'] = "Q", ['ㅄ'] = "qt",
        ['ㅅ'] = "t", ['ㅆ'] = "T",
        ['ㅇ'] = "d",
        ['ㅈ'] = "w", ['ㅉ'] = "W",
        ['ㅊ'] = "c",
        ['ㅋ'] = "z",
        ['ㅌ'] = "x",
        ['ㅍ'] = "v",
        ['ㅎ'] = "g",

        ['ㅏ'] = "k", ['ㅐ'] = "o", ['ㅑ'] = "i", ['ㅒ'] = "O",
        ['ㅓ'] = "j", ['ㅔ'] = "p", ['ㅕ'] = "u", ['ㅖ'] = "P",
        ['ㅗ'] = "h", ['ㅘ'] = "hk", ['ㅙ'] = "ho", ['ㅚ'] = "hl", ['ㅛ'] = "y",
        ['ㅜ'] = "n", ['ㅝ'] = "nj", ['ㅞ'] = "np", ['ㅟ'] = "nl", ['ㅠ'] = "b",
        ['ㅡ'] = "m", ['ㅢ'] = "ml", ['ㅣ'] = "l"
    };

    // 복모음 조합표
    private static readonly Dictionary<(char First, char Second), char> ComplexVowels = new()
    {
        [('ㅗ', 'ㅏ')] = 'ㅘ',
        [('ㅗ', 'ㅐ')] = 'ㅙ',
        [('ㅗ', 'ㅣ')] = 'ㅚ',
        [('ㅜ', 'ㅓ')] = 'ㅝ',
        [('ㅜ', 'ㅔ')] = 'ㅞ',
        [('ㅜ', 'ㅣ')] = 'ㅟ',
        [('ㅡ', 'ㅣ')] = 'ㅢ'
    };

    // 겹받침 조합표
    private static readonly Dictionary<(char First, char Second), char> ComplexJongseong = new()
    {
        [('ㄱ', 'ㅅ')] = 'ㄳ',
        [('ㄴ', 'ㅈ')] = 'ㄵ',
        [('ㄴ', 'ㅎ')] = 'ㄶ',
        [('ㄹ', 'ㄱ')] = 'ㄺ',
        [('ㄹ', 'ㅁ')] = 'ㄻ',
        [('ㄹ', 'ㅂ')] = 'ㄼ',
        [('ㄹ', 'ㅅ')] = 'ㄽ',
        [('ㄹ', 'ㅌ')] = 'ㄾ',
        [('ㄹ', 'ㅍ')] = 'ㄿ',
        [('ㄹ', 'ㅎ')] = 'ㅀ',
        [('ㅂ', 'ㅅ')] = 'ㅄ'
    };

    // 겹받침 분해표 (연음 시 앞/뒤 자음 분리)
    private static readonly Dictionary<char, (char First, char Second)> SplitComplexJongseong =
        ComplexJongseong.ToDictionary(kv => kv.Value, kv => kv.Key);

    // 스마트 부분 변환에서 "단어 경계"로 취급하는 문자
    private static readonly HashSet<char> BoundaryChars = new()
    {
        ' ', '\t', '\r', '\n', '(', ')', '[', ']', '{', '}', '<', '>',
        '"', '\'', ',', '.', '!', '?', ':', ';', '/', '\\', '-', '_', '+', '='
    };

    #endregion

    #region Convert - 공개 API
    /// <summary>
    /// 텍스트를 한영 변환한다.
    /// </summary>
    /// <param name="smartTailOnly">true면 마지막 경계 문자 뒤 구간만 변환하고 앞부분은 보존한다.</param>
    public static ConversionResult Convert(
        string input,
        ConversionDirection direction = ConversionDirection.Auto,
        bool smartTailOnly = false)
    {
        if (string.IsNullOrEmpty(input))
        {
            return new ConversionResult(string.Empty, "변환할 내용 없음", false);
        }

        if (smartTailOnly)
        {
            var (prefix, tail) = SplitLastSegment(input);
            if (!string.IsNullOrEmpty(prefix) && !string.IsNullOrEmpty(tail))
            {
                var tailResult = ConvertWhole(tail, direction);
                var merged = prefix + tailResult.ConvertedText;
                return new ConversionResult(
                    merged,
                    $"{tailResult.DirectionLabel} · 마지막 구간",
                    !string.Equals(input, merged, StringComparison.Ordinal),
                    tailResult.Direction);
            }
        }

        return ConvertWhole(input, direction);
    }

    #endregion

    #region ConvertWhole, SplitLastSegment, DetectDirection - 방향 결정 / 구간 분리
    /// <summary>입력 전체를 하나의 구간으로 보고 변환한다(방향 자동 감지 포함).</summary>
    private static ConversionResult ConvertWhole(string input, ConversionDirection direction)
    {
        var resolved = direction == ConversionDirection.Auto
            ? DetectDirection(input)
            : direction;

        if (resolved == ConversionDirection.EnglishToKorean)
        {
            var converted = ConvertEnglishToKorean(input);
            return new ConversionResult(
                converted,
                "영타 → 한글",
                !string.Equals(input, converted, StringComparison.Ordinal),
                ConversionDirection.EnglishToKorean);
        }

        var engConverted = ConvertKoreanToEnglish(input);
        return new ConversionResult(
            engConverted,
            "한타 → 영문",
            !string.Equals(input, engConverted, StringComparison.Ordinal),
            ConversionDirection.KoreanToEnglish);
    }

    /// <summary>
    /// 마지막 구분자(공백, 괄호, 따옴표 등) 이후의 구간만 분리한다.
    /// 예: "안녕하세요(ㅗ디ㅣㅐ" -> ("안녕하세요(", "ㅗ디ㅣㅐ")
    /// </summary>
    public static (string Prefix, string Tail) SplitLastSegment(string input)
    {
        int end = input.Length;
        while (end > 0 && BoundaryChars.Contains(input[end - 1]))
        {
            end--;
        }

        if (end == 0)
        {
            return (string.Empty, input);
        }

        int start = end - 1;
        while (start >= 0 && !BoundaryChars.Contains(input[start]))
        {
            start--;
        }

        int splitIndex = start + 1;
        if (splitIndex <= 0)
        {
            return (string.Empty, input);
        }

        return (input[..splitIndex], input[splitIndex..]);
    }

    /// <summary>
    /// 한글(음절·자모) 수가 영문 자판 문자 수 이상이면 한타→영문, 아니면 영타→한글로 판단한다.
    /// </summary>
    public static ConversionDirection DetectDirection(string input)
    {
        int koreanCount = 0;
        int latinCount = 0;

        foreach (char ch in input)
        {
            if (IsKoreanSyllable(ch) || IsJamo(ch))
            {
                koreanCount++;
            }
            else if (EngToJamo.ContainsKey(ch))
            {
                latinCount++;
            }
        }

        return koreanCount >= latinCount && koreanCount > 0
            ? ConversionDirection.KoreanToEnglish
            : ConversionDirection.EnglishToKorean;
    }

    #endregion

    #region ConvertEnglishToKorean - 영타 → 한글 (두벌식 조합기)
    /// <summary>
    /// 영문 키 입력을 두벌식 규칙으로 조합해 한글 문장으로 만든다.
    /// 초성·중성·종성 상태를 유지하며, 복모음·겹받침·연음(도깨비불)을 처리한다.
    /// 자판에 없는 문자는 그대로 통과시킨다.
    /// </summary>
    public static string ConvertEnglishToKorean(string input)
    {
        var sb = new StringBuilder(input.Length);

        int cho = -1;   // 현재 조합 중인 초성 인덱스 (-1 = 없음)
        int jung = -1;  // 중성 인덱스 (-1 = 없음)
        int jong = 0;   // 종성 인덱스 (0 = 없음)

        // 조합 중이던 글자를 결과에 확정하고 상태를 초기화한다.
        void FlushCurrent()
        {
            if (cho >= 0 && jung >= 0)
            {
                sb.Append((char)(0xAC00 + (cho * 21 * 28) + (jung * 28) + jong));
            }
            else if (cho >= 0)
            {
                sb.Append(Choseong[cho]);
            }
            else if (jung >= 0)
            {
                sb.Append(Jungseong[jung]);
            }

            cho = -1;
            jung = -1;
            jong = 0;
        }

        foreach (char raw in input)
        {
            // 자판에 없는 문자(공백, 숫자, 기호 등)는 조합을 끝내고 그대로 출력
            if (!EngToJamo.TryGetValue(raw, out char jamo))
            {
                FlushCurrent();
                sb.Append(raw);
                continue;
            }

            if (IsConsonant(jamo))
            {
                // ── 자음 ──
                if (cho < 0)
                {
                    if (jung >= 0)
                    {
                        FlushCurrent();
                    }
                    cho = Array.IndexOf(Choseong, jamo);
                    continue;
                }

                if (jung < 0)
                {
                    FlushCurrent();
                    cho = Array.IndexOf(Choseong, jamo);
                    continue;
                }

                if (jong == 0)
                {
                    int jongIdx = Array.IndexOf(Jongseong, jamo);
                    if (jongIdx > 0)
                    {
                        jong = jongIdx;
                    }
                    else
                    {
                        // ㄸ, ㅃ, ㅉ 등은 받침 불가 -> 다음 초성으로
                        FlushCurrent();
                        cho = Array.IndexOf(Choseong, jamo);
                    }
                    continue;
                }

                // 이미 받침이 있을 때 겹받침 시도
                char currentJong = Jongseong[jong];
                if (ComplexJongseong.TryGetValue((currentJong, jamo), out char combinedJong))
                {
                    jong = Array.IndexOf(Jongseong, combinedJong);
                }
                else
                {
                    FlushCurrent();
                    cho = Array.IndexOf(Choseong, jamo);
                }
            }
            else
            {
                // ── 모음 ──
                if (cho < 0)
                {
                    if (jung >= 0 && ComplexVowels.TryGetValue((Jungseong[jung], jamo), out char combined))
                    {
                        jung = Array.IndexOf(Jungseong, combined);
                    }
                    else
                    {
                        FlushCurrent();
                        jung = Array.IndexOf(Jungseong, jamo);
                    }
                    continue;
                }

                if (jung < 0)
                {
                    jung = Array.IndexOf(Jungseong, jamo);
                    continue;
                }

                if (jong == 0)
                {
                    if (ComplexVowels.TryGetValue((Jungseong[jung], jamo), out char combined))
                    {
                        jung = Array.IndexOf(Jungseong, combined);
                    }
                    else
                    {
                        FlushCurrent();
                        jung = Array.IndexOf(Jungseong, jamo);
                    }
                    continue;
                }

                // 받침이 있는 상태에서 모음이 오면 연음(도깨비불) 처리
                char currentJong = Jongseong[jong];
                if (SplitComplexJongseong.TryGetValue(currentJong, out var split))
                {
                    jong = Array.IndexOf(Jongseong, split.First);
                    FlushCurrent();
                    cho = Array.IndexOf(Choseong, split.Second);
                    jung = Array.IndexOf(Jungseong, jamo);
                }
                else
                {
                    jong = 0;
                    FlushCurrent();
                    cho = Array.IndexOf(Choseong, currentJong);
                    jung = Array.IndexOf(Jungseong, jamo);
                }
            }
        }

        FlushCurrent();
        return sb.ToString();
    }

    #endregion

    #region ConvertKoreanToEnglish - 한글 → 영문
    /// <summary>
    /// 한글 음절을 초·중·종성으로 분해해 대응하는 영문 자판 키로 바꾼다. 낱자 자모도 처리한다.
    /// </summary>
    public static string ConvertKoreanToEnglish(string input)
    {
        var sb = new StringBuilder(input.Length * 3);

        foreach (char ch in input)
        {
            if (IsKoreanSyllable(ch))
            {
                int offset = ch - 0xAC00;
                int choIdx = offset / (21 * 28);
                int jungIdx = (offset % (21 * 28)) / 28;
                int jongIdx = offset % 28;

                sb.Append(JamoToEng[Choseong[choIdx]]);
                sb.Append(JamoToEng[Jungseong[jungIdx]]);
                if (jongIdx > 0)
                {
                    sb.Append(JamoToEng[Jongseong[jongIdx]]);
                }
            }
            else if (JamoToEng.TryGetValue(ch, out string? mapped))
            {
                sb.Append(mapped);
            }
            else
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    #endregion

    #region IsKoreanSyllable, IsJamo, IsConsonant - 문자 판별
    /// <summary>완성형 한글 음절(가~힣)인지 여부.</summary>
    private static bool IsKoreanSyllable(char ch) => ch >= 0xAC00 && ch <= 0xD7A3;

    /// <summary>호환 자모(ㄱ~ㅣ)인지 여부.</summary>
    private static bool IsJamo(char ch) => (ch >= 0x3131 && ch <= 0x3163);

    /// <summary>초성 목록에 있으면 자음으로 본다.</summary>
    private static bool IsConsonant(char jamo) => Array.IndexOf(Choseong, jamo) >= 0;

    #endregion
}
