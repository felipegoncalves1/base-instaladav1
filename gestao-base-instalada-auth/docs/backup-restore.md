# Backup e restauração do banco (SQL Server)

> Reescrito na **B15 parte 2** (ADR-043). Substitui os scripts `db:backup`/`db:restore` do backend Node (mysqldump/mysql), desligado. O banco
> oficial é o SQL Server do backend .NET; não há ferramenta própria: o procedimento é T-SQL, rodado pelo DBA ou por quem tem a permissão.

## Antes de começar

- **Onde o arquivo fica:** `BACKUP ... TO DISK` grava no disco **do servidor SQL Server** (a pasta precisa existir lá e o serviço do SQL Server
  precisa poder escrever nela), não na máquina de quem roda o comando.
- **Como conectar sem expor senha:** SSMS/Azure Data Studio, ou `sqlcmd -S <servidor> -E` (autenticação do Windows). Não coloque a senha na
  linha de comando nem em arquivo versionado. A connection string da aplicação continua só na variável de ambiente `ConnectionStrings__BaseInstalada`.
- **Permissões:** backup = `db_backupoperator` (ou `db_owner`) no banco; restauração = `dbcreator` (banco novo) ou `sysadmin`/dono do banco (sobre um
  existente).
- **O que o backup não leva:** os **anexos** são arquivos na pasta `UPLOAD_DIR` (em desenvolvimento, `backend-dotnet/uploads`); copie a pasta junto
  (`robocopy <origem> <destino> /E`). As fotos de perfil estão no banco.
- **Segurança:** o `.bak` contém dados pessoais e as senhas de SMTP/AD gravadas pela tela de configurações (`system_configs`, texto puro — ADR-023).
  Guarde em local com acesso restrito; nunca versione (`backups/`, `*.bak`, `*.sql`, `*.dump` estão no `.gitignore`).
- **Azure SQL Database** não aceita `BACKUP TO DISK`: use a restauração para um ponto no tempo do portal ou a exportação `.bacpac` (SqlPackage).

## Backup

```sql
-- Troque o nome do banco e a pasta (do servidor). COPY_ONLY não interfere na cadeia de backups do DBA.
DECLARE @arquivo nvarchar(400) = N'D:\Backups\baseinstalada_dev_' + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmmss') + N'.bak';
BACKUP DATABASE [baseinstalada_dev]
    TO DISK = @arquivo
    WITH COPY_ONLY, CHECKSUM, INIT, COMPRESSION, STATS = 10;   -- edição Express: retire COMPRESSION
PRINT @arquivo;
```

Conferir o arquivo (não restaura nada):

```sql
RESTORE VERIFYONLY FROM DISK = N'D:\Backups\baseinstalada_dev_20261207_153000.bak' WITH CHECKSUM;
RESTORE HEADERONLY FROM DISK = N'D:\Backups\baseinstalada_dev_20261207_153000.bak';   -- data, banco de origem, tamanho
```

## Restauração

**Preferível: num banco novo**, para conferir antes de trocar. Os nomes lógicos dos arquivos vêm do `FILELISTONLY`:

```sql
RESTORE FILELISTONLY FROM DISK = N'D:\Backups\baseinstalada_dev_20261207_153000.bak';   -- colunas LogicalName e PhysicalName

RESTORE DATABASE [baseinstalada_dev_restaurado]
    FROM DISK = N'D:\Backups\baseinstalada_dev_20261207_153000.bak'
    WITH MOVE N'<LogicalName dos dados>' TO N'D:\Dados\baseinstalada_dev_restaurado.mdf',
         MOVE N'<LogicalName do log>'    TO N'D:\Dados\baseinstalada_dev_restaurado_log.ldf',
         CHECKSUM, STATS = 10;
```

**Sobre o banco existente (destrutivo — substitui tudo).** É o equivalente do `--confirm CONFIRMAR_RESTORE` do Node: só faça com um backup do estado
atual e depois de **parar a Api e o Worker** (`dev:all` encerrado).

```sql
USE [master];
ALTER DATABASE [baseinstalada_dev] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;   -- derruba as conexões abertas
RESTORE DATABASE [baseinstalada_dev]
    FROM DISK = N'D:\Backups\baseinstalada_dev_20261207_153000.bak'
    WITH REPLACE, CHECKSUM, STATS = 10;
ALTER DATABASE [baseinstalada_dev] SET MULTI_USER;
```

## Depois de restaurar

1. Confira as migrations aplicadas no banco restaurado (em `backend-dotnet/`, com a conexão carregada só no processo):
   `dotnet ef migrations list --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data` — as que aparecem como
   "Pending" são mais novas que o backup: `dotnet ef database update ...` (elas trazem as conversões de dados, que conferem e relatam).
2. Restaure os anexos (a pasta `UPLOAD_DIR`) do mesmo momento do backup.
3. Suba a Api e o Worker e confira com o teste de fumaça: `dotnet run --project tools/Techub.BaseInstalada.Smoke -- --url http://localhost:3000`
   ([smoke-homologacao.md](smoke-homologacao.md)).
4. Se restaurou num banco novo e quer usá-lo, troque o `Database=` da `ConnectionStrings__BaseInstalada` (variável de usuário) e reinicie o terminal.

## Retenção

Antes de apagar dados técnicos antigos ([retencao-dados.md](retencao-dados.md)), faça um backup completo como acima.
