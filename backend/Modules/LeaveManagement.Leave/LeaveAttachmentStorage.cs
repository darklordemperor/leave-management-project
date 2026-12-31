namespace LeaveManagement.Leave;

/// <summary>
/// The files themselves; the database only knows their names. Every instance of the API needs the same folder, because
/// each request can go to another one.
/// </summary>
internal sealed class LeaveAttachmentStorage(IConfiguration configuration)
{
    private readonly string root = configuration["ATTACHMENTS_DIR"] is { Length: > 0 } directory
        ? directory
        : Path.Combine(Path.GetTempPath(), "leave-management-attachments");

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(root);
        try
        {
            await using var file = File.Create(PathOf(key));
            await content.CopyToAsync(file, cancellationToken);
        }
        catch
        {
            Delete(key);
            throw;
        }
    }

    /// <summary>Null when the file is missing.</summary>
    public string? Find(string key)
    {
        return File.Exists(PathOf(key)) ? PathOf(key) : null;
    }

    public void Delete(string key)
    {
        File.Delete(PathOf(key));
    }

    private string PathOf(string key) => Path.GetFullPath(Path.Combine(root, key));
}
