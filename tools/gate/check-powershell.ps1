# PowerShell AST 静态门禁：校验仓库内 tools/、.agents/scripts/ 与 .agents/skills/ 下的所有 .ps1 脚本。
# 规则：
#   (a) 无语法错误（Parser.ParseFile errors == 0）；
#   (b) 无 `return switch` / `return if` 语法陷阱；
#   (c) 同一作用域内局部变量赋值不得与强类型参数（[Type]$Param）仅大小写不同或发生同名遮蔽
#       （显式 $script:/$env:/$global:/$private: 作用域除外）。
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repoRoot

$ErrorActionPreference = 'Continue'
$tracked = @(git ls-files -- '*.ps1' 2>$null | Where-Object { $_ -match '^(tools/|\.agents/scripts/|\.agents/skills/)' })
$ErrorActionPreference = 'Stop'

$fileList = New-Object System.Collections.Generic.List[string]
foreach ($rel in $tracked) {
    if ($rel -and -not $fileList.Contains($rel)) {
        $fileList.Add($rel)
    }
}
$selfRel = 'tools/gate/check-powershell.ps1'
if ((Test-Path -LiteralPath $selfRel) -and -not $fileList.Contains($selfRel)) {
    $fileList.Add($selfRel)
}

if ($fileList.Count -eq 0) {
    Write-Host 'check-powershell: no .ps1 files found.'
    exit 1
}

function Get-TypedParameters([object]$scopeAst) {
    $paramList = New-Object System.Collections.Generic.List[System.Management.Automation.Language.ParameterAst]
    if ($scopeAst -is [System.Management.Automation.Language.ScriptBlockAst]) {
        if ($scopeAst.ParamBlock) {
            foreach ($p in $scopeAst.ParamBlock.Parameters) { $paramList.Add($p) }
        }
    } elseif ($scopeAst -is [System.Management.Automation.Language.FunctionDefinitionAst]) {
        if ($scopeAst.Parameters) {
            foreach ($p in $scopeAst.Parameters) { $paramList.Add($p) }
        }
        if ($scopeAst.Body -and $scopeAst.Body.ParamBlock) {
            foreach ($p in $scopeAst.Body.ParamBlock.Parameters) { $paramList.Add($p) }
        }
    }

    $typed = @{}
    foreach ($p in $paramList) {
        $hasType = @($p.Attributes | Where-Object { $_ -is [System.Management.Automation.Language.TypeConstraintAst] }).Count -gt 0
        if ($hasType) {
            $paramName = $p.Name.VariablePath.UserPath
            if ($paramName) {
                $typed[$paramName] = $paramName
            }
        }
    }
    return $typed
}

function Unwrap-TargetVariable([System.Management.Automation.Language.ExpressionAst]$expr) {
    $cur = $expr
    while ($cur -is [System.Management.Automation.Language.ConvertExpressionAst] -or $cur -is [System.Management.Automation.Language.ParenExpressionAst]) {
        if ($cur -is [System.Management.Automation.Language.ConvertExpressionAst]) {
            $cur = $cur.Child
        } else {
            $cur = $cur.Pipeline.GetPureExpression()
        }
    }
    if ($cur -is [System.Management.Automation.Language.VariableExpressionAst]) {
        return $cur
    }
    return $null
}

$violations = New-Object System.Collections.Generic.List[string]

foreach ($rel in $fileList) {
    $fullPath = Join-Path $repoRoot ($rel -replace '/', '\')
    if (-not (Test-Path -LiteralPath $fullPath)) {
        continue
    }

    $tokens = $null
    $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($fullPath, [ref]$tokens, [ref]$errors)

    # (a) 语法错误检查
    if ($errors -and $errors.Count -gt 0) {
        foreach ($err in $errors) {
            $violations.Add("${rel}:$($err.Extent.StartLineNumber): syntax error [$($err.ErrorId)]: $($err.Message)")
        }
    }

    if ($null -eq $ast) {
        continue
    }

    # (b) return switch / return if 语法陷阱检查
    $returns = $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.ReturnStatementAst] }, $true)
    foreach ($ret in $returns) {
        $pipe = $ret.Pipeline
        if ($null -eq $pipe) { continue }
        $isTrap = $false
        $trapKind = ''
        if ($pipe -is [System.Management.Automation.Language.SwitchStatementAst]) {
            $isTrap = $true
            $trapKind = 'return switch'
        } elseif ($pipe -is [System.Management.Automation.Language.IfStatementAst]) {
            $isTrap = $true
            $trapKind = 'return if'
        } elseif ($pipe -is [System.Management.Automation.Language.PipelineAst] -and $pipe.PipelineElements.Count -gt 0) {
            $firstElem = $pipe.PipelineElements[0]
            if ($firstElem -is [System.Management.Automation.Language.CommandAst]) {
                $cmdName = $firstElem.GetCommandName()
                if ($cmdName -ieq 'if' -or $cmdName -ieq 'switch') {
                    $isTrap = $true
                    $trapKind = "return $cmdName"
                }
            }
        }
        if ($isTrap) {
            $violations.Add("${rel}:$($ret.Extent.StartLineNumber): forbidden '$trapKind' statement (PowerShell parses control keyword as command/syntax trap)")
        }
    }

    # (c) 强类型参数被同作用域内不同大小写的局部变量赋值遮蔽
    $scopes = New-Object System.Collections.Generic.List[object]
    $scopes.Add($ast)
    foreach ($fn in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
        $scopes.Add($fn)
    }

    foreach ($sc in $scopes) {
        $typedParams = Get-TypedParameters $sc
        if ($typedParams.Count -eq 0) { continue }

        $bodyAst = if ($sc -is [System.Management.Automation.Language.FunctionDefinitionAst]) { $sc.Body } else { $sc }
        if ($null -eq $bodyAst) { continue }

        # searchNestedScriptBlocks=$false：只检查当前作用域，不跨入内层函数或子脚本块。
        $assigns = $bodyAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] }, $false)
        foreach ($assign in $assigns) {
            $varExpr = Unwrap-TargetVariable $assign.Left
            if ($null -eq $varExpr) { continue }
            $vp = $varExpr.VariablePath
            if ($vp.IsScript -or $vp.IsGlobal -or $vp.IsPrivate -or -not [string]::IsNullOrEmpty($vp.DriveName)) {
                continue
            }
            $varName = $vp.UserPath
            foreach ($paramKey in $typedParams.Keys) {
                if ($varName -ieq $paramKey -and $varName -cne $paramKey) {
                    $violations.Add("${rel}:$($assign.Extent.StartLineNumber): variable '`$$varName' shadows typed parameter '`$$paramKey' with different casing")
                }
            }
        }

        $forEachNodes = $bodyAst.FindAll({ param($n) $n -is [System.Management.Automation.Language.ForEachStatementAst] }, $false)
        foreach ($fe in $forEachNodes) {
            if ($null -eq $fe.Variable) { continue }
            $vp = $fe.Variable.VariablePath
            if ($vp.IsScript -or $vp.IsGlobal -or $vp.IsPrivate -or -not [string]::IsNullOrEmpty($vp.DriveName)) {
                continue
            }
            $varName = $vp.UserPath
            foreach ($paramKey in $typedParams.Keys) {
                if ($varName -ieq $paramKey -and $varName -cne $paramKey) {
                    $violations.Add("${rel}:$($fe.Extent.StartLineNumber): foreach variable '`$$varName' shadows typed parameter '`$$paramKey' with different casing")
                }
            }
        }
    }
}

if ($violations.Count -gt 0) {
    Write-Host "check-powershell: $($violations.Count) violation(s) found across $($fileList.Count) script(s):" -ForegroundColor Red
    foreach ($v in $violations) {
        Write-Host "  $v" -ForegroundColor Red
    }
    exit 1
}

Write-Host "check-powershell: OK ($($fileList.Count) scripts checked)"
exit 0
