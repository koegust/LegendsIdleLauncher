param([string]$Notas, [Parameter(Mandatory)][string]$Pasta)
$ErrorActionPreference = 'Stop'
$texto = if ($Notas) { [IO.File]::ReadAllText($Notas).Trim() } else { '' }
if ($texto -match '^\[obrigatoria\]') { throw 'O marcador de atualizacao obrigatoria ja e adicionado pelo script.' }
if ($texto.Length -gt 8000) { throw 'O limite das notas e 8000 caracteres.' }
if (!$texto) { $texto = 'Sem notas adicionais para esta versao.' }
$destino = Join-Path $Pasta 'release-notes.md'
[IO.File]::WriteAllText($destino, ("[obrigatoria]" + [Environment]::NewLine * 2 + $texto))
$destino
