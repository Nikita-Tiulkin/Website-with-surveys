
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PollingSystem.Data;
using PollingSystem.Data.Entities;
using PollingSystem.Data.Enums;

namespace PollingSystem.Tests;

public class DatabaseModelTests
{
    private static AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options =
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

        return new AppDbContext(options);
    }

    [Theory]
    [InlineData(typeof(User), "users")]
    [InlineData(typeof(Survey), "surveys")]
    [InlineData(typeof(Question), "questions")]
    [InlineData(typeof(QuestionOption), "question_options")]
    [InlineData(typeof(SurveyResponse), "survey_responses")]
    [InlineData(typeof(Answer), "answers")]
    [InlineData(typeof(AnswerSelectedOption), "answer_selected_options")]
    [InlineData(typeof(ProcessedEvent), "processed_events")]
    [InlineData(typeof(WorkerLease), "worker_leases")]
    public void Model_EntityHasExpectedTableName(Type entityType, string expectedTableName)
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(entityType)!;

        Assert.NotNull(entity);
        Assert.Equal(expectedTableName, entity.GetTableName());
    }

    [Fact]
    public void Survey_HasExpectedPrimaryKey()
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(typeof(Survey))!;
        IKey primaryKey = entity.FindPrimaryKey()!;

        Assert.Equal("pk_surveys", primaryKey.GetName());
        Assert.Equal("Id", Assert.Single(primaryKey.Properties).Name);
    }

    [Fact]
    public void AnswerSelectedOption_HasCompositePrimaryKey()
    {
        using AppDbContext context = CreateContext();

        IEntityType entity =
            context.Model.FindEntityType(typeof(AnswerSelectedOption))!;

        IKey primaryKey = entity.FindPrimaryKey()!;

        Assert.Equal("pk_answer_selected_options", primaryKey.GetName());
        Assert.Equal(
            new[] { "AnswerId", "OptionId" },
            primaryKey.Properties.Select(property => property.Name).ToArray());
    }

    [Theory]
    [InlineData(typeof(User), "ux_users_normalized_email")]
    [InlineData(typeof(User), "ux_users_login")]
    [InlineData(typeof(Survey), "ix_surveys_author_created_at")]
    [InlineData(typeof(Survey), "ix_surveys_status_created_at")]
    [InlineData(typeof(Survey), "ix_surveys_status_ends_at")]
    [InlineData(typeof(Question), "ux_questions_survey_position")]
    [InlineData(typeof(QuestionOption), "ux_question_options_question_position")]
    [InlineData(typeof(Answer), "ux_answers_response_question")]
    [InlineData(typeof(Answer), "ix_answers_question_id")]
    [InlineData(typeof(SurveyResponse), "ux_survey_responses_survey_user")]
    [InlineData(typeof(SurveyResponse), "ix_survey_responses_user_submitted_at")]
    [InlineData(typeof(AnswerSelectedOption), "ix_answer_selected_options_option_id")]
    public void Model_EntityHasExpectedIndex(Type entityType, string expectedIndexName)
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(entityType)!;

        Assert.Contains(
            entity.GetIndexes(),
            index => index.GetDatabaseName() == expectedIndexName);
    }

    [Fact]
    public void SurveyStatus_UsesStringConversion()
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(typeof(Survey))!;
        IProperty property = entity.FindProperty(nameof(Survey.Status))!;

        ValueConverter converter = property.GetTypeMapping().Converter!;

        Assert.NotNull(converter);
        Assert.Equal(typeof(SurveyStatus), converter.ModelClrType);
        Assert.Equal(typeof(string), converter.ProviderClrType);
    }

    [Theory]
    [InlineData(SurveyStatus.Draft, "draft")]
    [InlineData(SurveyStatus.Active, "active")]
    [InlineData(SurveyStatus.Closed, "closed")]
    public void SurveyStatus_ConvertsToExpectedDatabaseValue(
        SurveyStatus status,
        string expectedValue)
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(typeof(Survey))!;
        IProperty property = entity.FindProperty(nameof(Survey.Status))!;

        object? convertedValue = property.GetTypeMapping()
            .Converter!
            .ConvertToProvider(status);

        Assert.Equal(expectedValue, convertedValue);
    }

    [Theory]
    [InlineData(QuestionType.SingleChoice, "single_choice")]
    [InlineData(QuestionType.MultipleChoice, "multiple_choice")]
    [InlineData(QuestionType.Text, "text")]
    public void QuestionType_ConvertsToExpectedDatabaseValue(
        QuestionType questionType,
        string expectedValue)
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(typeof(Question))!;
        IProperty property = entity.FindProperty(nameof(Question.Type))!;

        object? convertedValue = property.GetTypeMapping()
            .Converter!
            .ConvertToProvider(questionType);

        Assert.Equal(expectedValue, convertedValue);
    }

    [Fact]
    public void Question_HasUniqueSurveyPositionIndex()
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(typeof(Question))!;

        IIndex index = Assert.Single(
            entity.GetIndexes(),
            item => item.GetDatabaseName() == "ux_questions_survey_position");

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void QuestionOption_HasUniqueQuestionPositionIndex()
    {
        using AppDbContext context = CreateContext();

        IEntityType entity =
            context.Model.FindEntityType(typeof(QuestionOption))!;

        IIndex index = Assert.Single(
            entity.GetIndexes(),
            item => item.GetDatabaseName() ==
                "ux_question_options_question_position");

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Survey_HasExpectedAuthorRelationship()
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(typeof(Survey))!;

        IForeignKey foreignKey = Assert.Single(
            entity.GetForeignKeys(),
            item => item.Properties.Any(
                property => property.Name == nameof(Survey.AuthorId)));

        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Equal(typeof(User), foreignKey.PrincipalEntityType.ClrType);
    }

    [Fact]
    public void Question_HasExpectedSurveyRelationship()
    {
        using AppDbContext context = CreateContext();

        IEntityType entity = context.Model.FindEntityType(typeof(Question))!;

        IForeignKey foreignKey = Assert.Single(
            entity.GetForeignKeys(),
            item => item.Properties.Any(
                property => property.Name == nameof(Question.SurveyId)));

        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Equal(typeof(Survey), foreignKey.PrincipalEntityType.ClrType);
    }
}
