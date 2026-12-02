namespace AppTemplate.Application.Core.Common.Ports;

public sealed record EmailMessage(string Subject, string HtmlBody, string TextBody);
