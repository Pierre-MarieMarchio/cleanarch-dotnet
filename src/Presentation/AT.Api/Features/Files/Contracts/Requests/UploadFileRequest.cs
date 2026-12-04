using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Api.Features.Files.Contracts.Requests;

/// <summary>The fields of a <c>multipart/form-data</c> upload.</summary>
/// <param name="Category">One of the categories configured in <c>Files:Categories</c>.</param>
/// <param name="Files">
/// The parts named <c>file</c>: exactly one is required, and its <c>Content-Type</c> is the declared
/// media type. A part sent under another name is ignored.
/// </param>
/// <param name="Name">A label and download name; the part's file name when absent or blank.</param>
public sealed record UploadFileRequest(
    string? Category,
    [FromForm(Name = "file")]
    [property: FromForm(Name = "file")]
    IFormFileCollection? Files,
    string? Name);
