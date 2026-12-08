using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Techub.Core.Application.Storage;

namespace Techub.Core.Api.Storage;

/// <summary>
/// Arquivos em disco local sob uma pasta base (o FileStorageService do Node: <c>UPLOAD_DIR</c>, padrão <c>./uploads</c> relativo à
/// pasta de trabalho do processo). O caminho gravado no banco é relativo e com "/" (<c>ciclo/12/&lt;uuid&gt;.pdf</c>), o mesmo do
/// Node: apontando as duas aplicações para a mesma pasta, cada uma lê os arquivos da outra. Todo caminho é conferido para não sair
/// da pasta base.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _baseDirectory;

    /// <param name="baseDirectory">Pasta base; relativa = a partir da pasta de trabalho do processo (o <c>process.cwd()</c> do Node).</param>
    public LocalFileStorage(string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory)) throw new ArgumentException("Informe a pasta dos arquivos.", nameof(baseDirectory));
        _baseDirectory = Path.GetFullPath(baseDirectory, Directory.GetCurrentDirectory());
    }

    /// <summary>Pasta base absoluta.</summary>
    public string BaseDirectory => _baseDirectory;

    public async Task<StoredFile> SaveAsync(string subDirectory, string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        var storagePath = $"{subDirectory.Trim('/')}/{fileName}";
        var absolute = Resolve(storagePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        await File.WriteAllBytesAsync(absolute, content, cancellationToken);
        var size = new FileInfo(absolute).Length;
        return new StoredFile(storagePath, fileName, size, Convert.ToHexStringLower(SHA256.HashData(content)));
    }

    public Stream? OpenRead(string storagePath)
    {
        var absolute = Resolve(storagePath);
        return File.Exists(absolute)
            ? new FileStream(absolute, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan)
            : null;
    }

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        try
        {
            var absolute = Resolve(storagePath);
            if (File.Exists(absolute)) File.Delete(absolute);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Melhor esforço, como o Node: a exclusão lógica no banco já esconde o registro.
        }
        return Task.CompletedTask;
    }

    /// <summary>Caminho absoluto de <paramref name="storagePath"/>; recusa o que sairia da pasta base (defesa contra "../").</summary>
    public string Resolve(string storagePath)
    {
        var absolute = Path.GetFullPath(Path.Combine(_baseDirectory, storagePath.Replace('\\', '/').TrimStart('/')));
        var root = _baseDirectory.EndsWith(Path.DirectorySeparatorChar) ? _baseDirectory : _baseDirectory + Path.DirectorySeparatorChar;
        if (!absolute.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("Caminho de arquivo fora da pasta de armazenamento.", nameof(storagePath));
        return absolute;
    }
}

public static class LocalFileStorageExtensions
{
    /// <summary>Registra o <see cref="LocalFileStorage"/> como <see cref="IFileStorage"/> (pasta base relativa à pasta de trabalho).</summary>
    public static IServiceCollection AddTechubLocalFileStorage(this IServiceCollection services, string baseDirectory) =>
        services.AddSingleton<IFileStorage>(_ => new LocalFileStorage(baseDirectory));
}
