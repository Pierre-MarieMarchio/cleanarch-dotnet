namespace AppTemplate.Presentation.Core.Http.Errors;

public sealed record ExceptionProblem(int Status, string Title, string Code, string Detail);
