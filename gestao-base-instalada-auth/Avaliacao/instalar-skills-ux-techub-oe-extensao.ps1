# Instalacao de skills UX/UI diretamente no projeto para a extensao Claude Code no VS Code.
# NAO requer o comando 'claude' no PATH. Requer somente Git.
# Nao executa scripts de terceiros; faz clone e copia as pastas das skills.
# Nao altera o codigo da aplicacao, nem cria remotes no repositorio do projeto.
$ErrorActionPreference = 'Stop'

$Project = 'C:\Users\felipe.goncalves\Documents\Projeto Base instalada\base-instalada\gestao-base-instalada-auth'
$Sources = Join-Path $env:LOCALAPPDATA 'ClaudeCode-UX-Skill-Sources'
$Skills = Join-Path $Project '.claude\skills'

if (-not (Test-Path -LiteralPath $Project -PathType Container)) {
    throw "Projeto nao encontrado: $Project"
}
if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw 'Git nao encontrado no PATH. Instale o Git for Windows antes de executar.'
}
New-Item -ItemType Directory -Force -Path $Sources, $Skills | Out-Null

function Get-SourceRepo {
    param([string]$Name, [string]$URL)
    $dest = Join-Path $Sources $Name
    if (-not (Test-Path -LiteralPath $dest)) {
        Write-Host "Baixando $Name..." -ForegroundColor Cyan
        & git clone --depth 1 $URL $dest
        if ($LASTEXITCODE -ne 0) { throw "Falha ao baixar $Name" }
    } else {
        Write-Host "Repositorio de origem ja baixado: $Name" -ForegroundColor Yellow
    }
    return $dest
}

function Install-ProjectSkill {
    param([string]$Name, [string]$SourceFolder)
    $sourceSkill = Join-Path $SourceFolder 'SKILL.md'
    $dest = Join-Path $Skills $Name
    if (-not (Test-Path -LiteralPath $sourceSkill -PathType Leaf)) {
        throw "Skill nao encontrada no repositorio: $sourceSkill"
    }
    if (Test-Path -LiteralPath (Join-Path $dest 'SKILL.md')) {
        Write-Host "Ja instalada: $Name" -ForegroundColor Yellow
        return $dest
    }
    if (Test-Path -LiteralPath $dest) {
        throw "Destino incompleto ja existe: $dest. Revise antes de tentar novamente."
    }
    Copy-Item -LiteralPath $SourceFolder -Destination $dest -Recurse -Force
    if (-not (Test-Path -LiteralPath (Join-Path $dest 'SKILL.md'))) {
        throw "Falha na copia da skill: $Name"
    }
    Write-Host "[OK] $Name" -ForegroundColor Green
    return $dest
}

function Replace-SkillText {
    param([string]$Folder, [string]$Old, [string]$New)
    Get-ChildItem -LiteralPath $Folder -Filter '*.md' -File -Recurse | ForEach-Object {
        $path = $_.FullName
        $contents = [System.IO.File]::ReadAllText($path)
        if ($contents.Contains($Old)) {
            [System.IO.File]::WriteAllText($path, $contents.Replace($Old, $New), [System.Text.UTF8Encoding]::new($false))
        }
    }
}

Write-Host 'Instalando as 5 skills de auditoria e a dependecia ui-ux-pro-max...' -ForegroundColor Cyan
Write-Host "Projeto: $Project"

# 1. Frontend Design Audit - instalacao como skill de projeto (sem plugin CLI).
$repo = Get-SourceRepo 'frontend-design-audit' 'https://github.com/mistyhx/frontend-design-audit.git'
$fd = Install-ProjectSkill 'frontend-design-audit' (Join-Path $repo '.claude\skills\frontend-design-audit')
$refsSrc = Join-Path $repo 'references'
$refsDest = Join-Path $fd 'references'
if ((Test-Path -LiteralPath $refsSrc) -and (-not (Test-Path -LiteralPath $refsDest))) {
    Copy-Item -LiteralPath $refsSrc -Destination $refsDest -Recurse -Force
}
# A skill original referencia arquivos no nivel do repositorio; ajusta para a copia local.
Replace-SkillText -Folder $fd -Old '../../../references/' -New 'references/'

# 2. UX Audit.
$repo = Get-SourceRepo 'ux-audit' 'https://github.com/sabirmgd/ux-audit.git'
$ux = Install-ProjectSkill 'ux-audit' $repo

# 3. UXUI Audit.
$repo = Get-SourceRepo 'uxui-audit-skill' 'https://github.com/GuidanceStudio/uxui-audit-skill.git'
$uxui = Install-ProjectSkill 'uxui-audit' (Join-Path $repo 'uxui-audit')

# 4. Frontend Design, skill oficial da Anthropic.
$repo = Get-SourceRepo 'anthropic-skills' 'https://github.com/anthropics/skills.git'
$design = Install-ProjectSkill 'frontend-design' (Join-Path $repo 'skills\frontend-design')

# Dependencia de conhecimento UI/UX usada pela UI Audit.
$repo = Get-SourceRepo 'ui-ux-pro-max-skill' 'https://github.com/nextlevelbuilder/ui-ux-pro-max-skill.git'
$pro = Install-ProjectSkill 'ui-ux-pro-max' (Join-Path $repo '.claude\skills\ui-ux-pro-max')
# Adaptar caminhos destinados ao instalador como plugin para o projeto local.
Replace-SkillText -Folder $pro -Old '${CLAUDE_PLUGIN_ROOT}/.claude/skills/ui-ux-pro-max/' -New '.claude/skills/ui-ux-pro-max/'

# 5. UI Audit - configurada para usar dependencias locais em vez de plugins globais.
$repo = Get-SourceRepo 'ui-audit-skill' 'https://github.com/scottkw/ui-audit-skill.git'
$ui = Install-ProjectSkill 'ui-audit' (Join-Path $repo 'skills\ui-audit')
$uiFile = Join-Path $ui 'SKILL.md'
$uiText = [System.IO.File]::ReadAllText($uiFile)
$start = $uiText.IndexOf('## Step 0: Dependency Check')
$end = $uiText.IndexOf('## Report Directory')
if (($start -ge 0) -and ($end -gt $start)) {
    $replacement = @'
## Step 0: Dependency Check (local VS Code installation)

This project uses Claude Code through the VS Code extension, with locally installed skills.
Before using this skill, confirm that these two skill files exist relative to the
project root:
- `.claude/skills/ui-ux-pro-max/SKILL.md`
- `.claude/skills/frontend-design/SKILL.md`
Read both skills if needed; these are valid LOCAL dependencies. Do not require
`enabledPlugins` entries in the user's global Claude settings and do not run any
`claude plugin` commands. If a dependency is missing, report the gap.

For a REPORT-ONLY audit, perform only the diagnosis and review. Do NOT enter
redesign, implementation, or post-implementation verification phases. Follow the
user's explicit report output directory and do not change application code.

'@
    $uiText = $uiText.Substring(0, $start) + $replacement + $uiText.Substring($end)
    [System.IO.File]::WriteAllText($uiFile, $uiText, [System.Text.UTF8Encoding]::new($false))
}

Write-Host ''
Write-Host 'Verificacao das 6 skills locais:' -ForegroundColor Cyan
foreach ($name in @('frontend-design-audit','ux-audit','uxui-audit','frontend-design','ui-ux-pro-max','ui-audit')) {
    $path = Join-Path (Join-Path $Skills $name) 'SKILL.md'
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Verificacao falhou: $path"
    }
    Write-Host "[OK] $name" -ForegroundColor Green
}
Write-Host ''
Write-Host 'Concluido. NENHUMA instalacao do executavel claude foi necessaria.' -ForegroundColor Green
Write-Host 'No VS Code: File > Open Folder > abra techub-oe-development.'
Write-Host 'Depois crie uma NOVA conversa na extensao Claude Code e cole o prompt.'
Write-Host 'Revise as skills de terceiros antes de conceder permissoes a scripts e acessos externos.'
