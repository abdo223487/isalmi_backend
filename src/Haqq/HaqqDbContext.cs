using Microsoft.EntityFrameworkCore;

namespace IslamiApi.Haqq;

public class HaqqDbContext(DbContextOptions<HaqqDbContext> options) : DbContext(options)
{
    public DbSet<Surah> Surahs => Set<Surah>();
    public DbSet<Ayah> Ayahs => Set<Ayah>();
    public DbSet<AyahWord> AyahWords => Set<AyahWord>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<AyahWordLesson> AyahWordLessons => Set<AyahWordLesson>();
    public DbSet<TajweedSpan> TajweedSpans => Set<TajweedSpan>();
    public DbSet<Reciter> Reciters => Set<Reciter>();
    public DbSet<AyahAudio> AyahAudios => Set<AyahAudio>();
    public DbSet<LearningContent> LearningContents => Set<LearningContent>();
    public DbSet<TestContent> TestContents => Set<TestContent>();
    public DbSet<LessonProgress> LessonProgresses => Set<LessonProgress>();
    public DbSet<RecitationAttempt> RecitationAttempts => Set<RecitationAttempt>();
    public DbSet<AnalysisResult> AnalysisResults => Set<AnalysisResult>();
    public DbSet<PronunciationError> PronunciationErrors => Set<PronunciationError>();
    public DbSet<MemorisationGoal> MemorisationGoals => Set<MemorisationGoal>();
    public DbSet<GoalAyah> GoalAyahs => Set<GoalAyah>();
    public DbSet<MemoAttempt> MemoAttempts => Set<MemoAttempt>();
    public DbSet<AttemptAyah> AttemptAyahs => Set<AttemptAyah>();
    public DbSet<MemoError> MemoErrors => Set<MemoError>();
    public DbSet<RevisionTask> RevisionTasks => Set<RevisionTask>();
    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<UserAchievement> UserAchievements => Set<UserAchievement>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<LinkCode> LinkCodes => Set<LinkCode>();
    public DbSet<ResetCode> ResetCodes => Set<ResetCode>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("haqq");
        b.Entity<Surah>(e =>
        {
            e.ToTable("surah");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("surah_id");
            e.Property(x => x.NameAr).HasColumnName("name_ar");
            e.Property(x => x.NameEn).HasColumnName("name_en");
            e.Property(x => x.Number).HasColumnName("number");
            e.Property(x => x.AyahCount).HasColumnName("ayah_count");
            e.Property(x => x.RevelationType).HasColumnName("revelation_type");
        });
        b.Entity<Ayah>(e =>
        {
            e.ToTable("ayah");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("ayah_id");
            e.Property(x => x.SurahId).HasColumnName("surah_id");
            e.Property(x => x.Number).HasColumnName("number");
            e.Property(x => x.Text).HasColumnName("text");
            e.Property(x => x.PageNumber).HasColumnName("page_number");
        });
        b.Entity<AyahWord>(e =>
        {
            e.ToTable("ayah_word");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("word_id");
            e.Property(x => x.AyahId).HasColumnName("ayah_id");
            e.Property(x => x.WordText).HasColumnName("word_text");
            e.Property(x => x.WordOrder).HasColumnName("word_order");
        });
        b.Entity<Lesson>(e =>
        {
            e.ToTable("lesson");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("lesson_id");
            e.Property(x => x.AdminId).HasColumnName("admin_id");
            e.Property(x => x.Title).HasColumnName("title");
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.ImageUrl).HasColumnName("image_url");
            e.Property(x => x.ColorCode).HasColumnName("color_code");
        });
        b.Entity<AyahWordLesson>(e =>
        {
            e.ToTable("ayah_word_lesson");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.WordId).HasColumnName("word_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
        });
        b.Entity<TajweedSpan>(e =>
        {
            e.ToTable("tajweed_span");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.WordId).HasColumnName("word_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
            e.Property(x => x.StartChar).HasColumnName("start_char");
            e.Property(x => x.EndChar).HasColumnName("end_char");
        });
        b.Entity<Reciter>(e =>
        {
            e.ToTable("reciter");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("reciter_id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.ImageUrl).HasColumnName("image_url");
        });
        b.Entity<AyahAudio>(e =>
        {
            e.ToTable("ayah_audio");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("audio_id");
            e.Property(x => x.AyahId).HasColumnName("ayah_id");
            e.Property(x => x.ReciterId).HasColumnName("reciter_id");
            e.Property(x => x.AudioUrl).HasColumnName("audio_url");
            e.Property(x => x.Duration).HasColumnName("duration");
        });
        b.Entity<LearningContent>(e =>
        {
            e.ToTable("lesson_learning_content");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("content_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
            e.Property(x => x.AnimationUrl).HasColumnName("animation_url");
            e.Property(x => x.Explanation).HasColumnName("explanation");
            e.Property(x => x.AudioUrl).HasColumnName("audio_url");
            e.Property(x => x.Duration).HasColumnName("duration");
        });
        b.Entity<TestContent>(e =>
        {
            e.ToTable("lesson_test_content");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("test_content_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
            e.Property(x => x.ExpectedText).HasColumnName("expected_text");
            e.Property(x => x.AudioReferenceUrl).HasColumnName("audio_reference_url");
        });
        b.Entity<LessonProgress>(e =>
        {
            e.ToTable("user_lesson_progress");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("progress_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
            e.Property(x => x.IsCompleted).HasColumnName("is_completed");
            e.Property(x => x.ProgressPct).HasColumnName("progress_pct");
            e.Property(x => x.BestAccuracy).HasColumnName("best_accuracy");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });
        b.Entity<RecitationAttempt>(e =>
        {
            e.ToTable("recitation_attempt");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("attempt_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
            e.Property(x => x.RecordingUrl).HasColumnName("recording_url");
            e.Property(x => x.Status).HasColumnName("status");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
        b.Entity<AnalysisResult>(e =>
        {
            e.ToTable("speech_analysis_result");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("result_id");
            e.Property(x => x.AttemptId).HasColumnName("attempt_id");
            e.Property(x => x.Accuracy).HasColumnName("accuracy");
            e.Property(x => x.Passed).HasColumnName("passed");
            e.Property(x => x.AnalysisDetails).HasColumnName("analysis_details");
        });
        b.Entity<PronunciationError>(e =>
        {
            e.ToTable("pronunciation_error");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("error_id");
            e.Property(x => x.ResultId).HasColumnName("result_id");
            e.Property(x => x.WordId).HasColumnName("word_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
            e.Property(x => x.Word).HasColumnName("word");
            e.Property(x => x.ErrorType).HasColumnName("error_type");
            e.Property(x => x.Expected).HasColumnName("expected");
            e.Property(x => x.Actual).HasColumnName("actual");
            e.Property(x => x.Feedback).HasColumnName("feedback");
        });
        b.Entity<MemorisationGoal>(e =>
        {
            e.ToTable("memorisation_goal");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("goal_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.SurahId).HasColumnName("surah_id");
            e.Property(x => x.StartAyahNumber).HasColumnName("start_ayah_number");
            e.Property(x => x.EndAyahNumber).HasColumnName("end_ayah_number");
            e.Property(x => x.TargetAyahCount).HasColumnName("target_ayah_count");
            e.Property(x => x.Frequency).HasColumnName("frequency");
            e.Property(x => x.StartDate).HasColumnName("start_date");
            e.Property(x => x.DueDate).HasColumnName("due_date");
            e.Property(x => x.Status).HasColumnName("status");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
        b.Entity<GoalAyah>(e =>
        {
            e.ToTable("goal_ayah");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("goal_ayah_id");
            e.Property(x => x.GoalId).HasColumnName("goal_id");
            e.Property(x => x.AyahId).HasColumnName("ayah_id");
            e.Property(x => x.IsCompleted).HasColumnName("is_completed");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
        });
        b.Entity<MemoAttempt>(e =>
        {
            e.ToTable("memorisation_attempt");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("memo_attempt_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.GoalId).HasColumnName("goal_id");
            e.Property(x => x.RecordingUrl).HasColumnName("recording_url");
            e.Property(x => x.TranscribedText).HasColumnName("transcribed_text");
            e.Property(x => x.Status).HasColumnName("status");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
        b.Entity<AttemptAyah>(e =>
        {
            e.ToTable("attempt_ayah");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("attempt_ayah_id");
            e.Property(x => x.MemoAttemptId).HasColumnName("memo_attempt_id");
            e.Property(x => x.AyahId).HasColumnName("ayah_id");
            e.Property(x => x.IsCorrect).HasColumnName("is_correct");
            e.Property(x => x.Accuracy).HasColumnName("accuracy");
        });
        b.Entity<MemoError>(e =>
        {
            e.ToTable("memorisation_error");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("memo_error_id");
            e.Property(x => x.AttemptAyahId).HasColumnName("attempt_ayah_id");
            e.Property(x => x.LessonId).HasColumnName("lesson_id");
            e.Property(x => x.ExpectedText).HasColumnName("expected_text");
            e.Property(x => x.ActualText).HasColumnName("actual_text");
            e.Property(x => x.ErrorType).HasColumnName("error_type");
            e.Property(x => x.Feedback).HasColumnName("feedback");
        });
        b.Entity<RevisionTask>(e =>
        {
            e.ToTable("revision_task");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("task_id");
            e.Property(x => x.GoalId).HasColumnName("goal_id");
            e.Property(x => x.DueDate).HasColumnName("due_date");
            e.Property(x => x.Status).HasColumnName("status");
        });
        b.Entity<Achievement>(e =>
        {
            e.ToTable("achievement");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("achievement_id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.Criteria).HasColumnName("criteria");
        });
        b.Entity<UserAchievement>(e =>
        {
            e.ToTable("user_achievement");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("user_achievement_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.AchievementId).HasColumnName("achievement_id");
            e.Property(x => x.EarnedAt).HasColumnName("earned_at");
        });
        b.Entity<Device>(e =>
        {
            e.ToTable("device");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("device_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.DeviceName).HasColumnName("device_name");
            e.Property(x => x.LinkedAt).HasColumnName("linked_at");
        });
        b.Entity<LinkCode>(e =>
        {
            e.ToTable("device_link_code");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.CodeHash).HasColumnName("code_hash");
            e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        });
        b.Entity<ResetCode>(e =>
        {
            e.ToTable("password_reset_code");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Email).HasColumnName("email");
            e.Property(x => x.CodeHash).HasColumnName("code_hash");
            e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            e.Property(x => x.Attempts).HasColumnName("attempts");
        });
    }
}
