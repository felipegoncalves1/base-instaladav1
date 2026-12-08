namespace Techub.Core.Application.Storage;

/// <summary>
/// Arquivo gravado no armazenamento: caminho relativo à pasta base com "/" (o que vai para o banco), nome do arquivo, tamanho em
/// bytes e SHA-256 em hexadecimal minúsculo (o <c>StoredFile</c> do FileStorageService do Node).
/// </summary>
public sealed record StoredFile(string StoragePath, string FileName, long SizeBytes, string Checksum);

/// <summary>
/// Armazenamento de arquivos enviados (anexos), com caminhos relativos a uma pasta base — porta do FileStorageService do Node.
/// A implementação local fica no Core.Api (<c>LocalFileStorage</c>); outra (nuvem) pode ser trocada sem mexer nos casos de uso.
/// </summary>
public interface IFileStorage
{
    /// <summary>Grava <paramref name="content"/> em <c>&lt;base&gt;/&lt;subDirectory&gt;/&lt;fileName&gt;</c> (cria as pastas).</summary>
    Task<StoredFile> SaveAsync(string subDirectory, string fileName, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>Abre o arquivo para leitura; nulo se não existir.</summary>
    Stream? OpenRead(string storagePath);

    /// <summary>Apaga o arquivo; não falha se ele já não existir nem se o sistema de arquivos recusar (melhor esforço).</summary>
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default);
}
