namespace HanEngFix.Models;

/// <summary>최근 변환 기록 한 건.</summary>
public sealed class ConversionRecord
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public string OriginalText { get; init; } = string.Empty;
    public string ConvertedText { get; init; } = string.Empty;
    public string DirectionLabel { get; init; } = string.Empty;
    public bool UsedSmartTail { get; init; }

    /// <summary>목록에 표시할 시각(HH:mm:ss).</summary>
    public string TimeText => Timestamp.ToString("HH:mm:ss");

    /// <summary>목록에 표시할 "원문 → 변환문" 한 줄.</summary>
    public string PreviewLine => $"{OriginalText} → {ConvertedText}";
}
