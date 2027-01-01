namespace AEAssist4.ContentPacks;

// Endpoint violations must never trigger a fallback to loose files.
internal sealed class RepositoryEndpointException(string message) : IOException(message);
