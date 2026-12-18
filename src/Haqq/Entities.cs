namespace IslamiApi.Haqq;

public class Surah
{
    public int Id { get; set; }
    public string NameAr { get; set; } = "";
    public string NameEn { get; set; } = "";
    public int Number { get; set; }
    public int AyahCount { get; set; }
    public string RevelationType { get; set; } = "";
}

public class Ayah
{
    public int Id { get; set; }
    public int SurahId { get; set; }
    public int Number { get; set; }
    public string Text { get; set; } = "";
    public int PageNumber { get; set; }
}

public class AyahWord
{
    public int Id { get; set; }
    public int AyahId { get; set; }
    public string WordText { get; set; } = "";
    public int WordOrder { get; set; }
}

public class Lesson
{
    public int Id { get; set; }
    public int AdminId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? ImageUrl { get; set; }
    public string? ColorCode { get; set; }
}

public class AyahWordLesson
{
    public int Id { get; set; }
    public int WordId { get; set; }
    public int LessonId { get; set; }
}

public class TajweedSpan
{
    public int Id { get; set; }
    public int WordId { get; set; }
    public int LessonId { get; set; }
    public int StartChar { get; set; }
    public int EndChar { get; set; }
}

public class Reciter
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? ImageUrl { get; set; }
}

public class AyahAudio
{
    public int Id { get; set; }
    public int AyahId { get; set; }
    public int ReciterId { get; set; }
    public string AudioUrl { get; set; } = "";
    public int? Duration { get; set; }
}

public class LearningContent
{
    public int Id { get; set; }
    public int LessonId { get; set; }
    public string? AnimationUrl { get; set; }
    public string Explanation { get; set; } = "";
    public string? AudioUrl { get; set; }
    public int? Duration { get; set; }
}

public class TestContent
{
    public int Id { get; set; }
    public int LessonId { get; set; }
    public string ExpectedText { get; set; } = "";
    public string? AudioReferenceUrl { get; set; }
}

public class LessonProgress
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int LessonId { get; set; }
    public bool IsCompleted { get; set; }
    public decimal ProgressPct { get; set; }
    public decimal? BestAccuracy { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class RecitationAttempt
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int LessonId { get; set; }
    public string RecordingUrl { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class AnalysisResult
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public decimal Accuracy { get; set; }
    public bool Passed { get; set; }
    public string? AnalysisDetails { get; set; }
}

public class PronunciationError
{
    public int Id { get; set; }
    public int ResultId { get; set; }
    public int? WordId { get; set; }
    public int? LessonId { get; set; }
    public string Word { get; set; } = "";
    public string ErrorType { get; set; } = "";
    public string? Expected { get; set; }
    public string? Actual { get; set; }
    public string? Feedback { get; set; }
}

public class MemorisationGoal
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int SurahId { get; set; }
    public int StartAyahNumber { get; set; }
    public int EndAyahNumber { get; set; }
    public int TargetAyahCount { get; set; }
    public string Frequency { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime DueDate { get; set; }
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class GoalAyah
{
    public int Id { get; set; }
    public int GoalId { get; set; }
    public int AyahId { get; set; }
    public bool IsCompleted { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class MemoAttempt
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int GoalId { get; set; }
    public string RecordingUrl { get; set; } = "";
    public string? TranscribedText { get; set; }
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class AttemptAyah
{
    public int Id { get; set; }
    public int MemoAttemptId { get; set; }
    public int AyahId { get; set; }
    public bool IsCorrect { get; set; }
    public decimal Accuracy { get; set; }
}

public class MemoError
{
    public int Id { get; set; }
    public int AttemptAyahId { get; set; }
    public int? LessonId { get; set; }
    public string ExpectedText { get; set; } = "";
    public string? ActualText { get; set; }
    public string ErrorType { get; set; } = "";
    public string? Feedback { get; set; }
}

public class RevisionTask
{
    public int Id { get; set; }
    public int GoalId { get; set; }
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = "";
}

public class Achievement
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Criteria { get; set; } = "";
}

public class UserAchievement
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int AchievementId { get; set; }
    public DateTime EarnedAt { get; set; }
}

public class Device
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string DeviceName { get; set; } = "";
    public DateTime LinkedAt { get; set; }
}

public class LinkCode
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}

public class ResetCode
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public int Attempts { get; set; }
}
