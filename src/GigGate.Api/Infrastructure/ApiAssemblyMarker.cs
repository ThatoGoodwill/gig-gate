namespace GigGate.Api.Infrastructure;

/// <summary>
/// Lets tests name the API's assembly without writing "Program", which is ambiguous when a test project
/// also references another web project (the mock payment service has its own Program).
/// </summary>
public sealed class ApiAssemblyMarker;
