<#
  M1-S7 模块验收演示脚本
  覆盖《模块化开发步骤确认.md》M1-S7 前两项：
    ① 演示：建物料 → 建仓库 → 建车间与产线 → 建工艺路线与工序
    ② 物料编码重复时返回预期业务错误码（409 Mes:Material:CodeDuplicated）
  前置：Mes.HttpApi.Host 已启动（https://localhost:44334），管理员账号可登录。
  用法：powershell -ExecutionPolicy Bypass -File scripts\acceptance\m1-s7-acceptance.ps1
  特点：每次运行使用时间戳后缀编码，不复用历史数据，可重复执行；结束时输出 PASS/FAIL 汇总。
#>
$ErrorActionPreference = 'Stop'
Add-Type @"
using System.Net;using System.Security.Cryptography.X509Certificates;
public class TrustAllS7 : ICertificatePolicy { public bool CheckValidationResult(ServicePoint sp, X509Certificate c, WebRequest r, int p){return true;} }
"@
[System.Net.ServicePointManager]::CertificatePolicy = New-Object TrustAllS7
$base = 'https://localhost:44334'
$stamp = Get-Date -Format 'MMddHHmmss'

$tok = (Invoke-RestMethod -Uri "$base/connect/token" -Method Post -Body @{grant_type='password';client_id='Mes_App';username='admin@abp.io';password='Mes@Dev2026!';scope='offline_access Mes'} -ContentType 'application/x-www-form-urlencoded').access_token
$H = @{Authorization="Bearer $tok";'Accept-Language'='zh-Hans'}

function Req($m,$path,$body){
  $p = @{Uri="$base$path";Method=$m;UseBasicParsing=$true;Headers=$H}
  if($body){$p['Body']=[Text.Encoding]::UTF8.GetBytes($body);$p['ContentType']='application/json; charset=utf-8'}
  try{ $r = Invoke-WebRequest @p; return @{s=[int]$r.StatusCode; done=$true; body=$r.Content} }
  catch [System.Net.WebException]{
    $resp = $_.Exception.Response
    if($resp){ $sr = New-Object IO.StreamReader($resp.GetResponseStream()); return @{s=[int]$resp.StatusCode; done=$false; body=$sr.ReadToEnd()} }
    return @{s=0; done=$false; body=$_.Exception.Message}
  }
}
function J($o){ if(-not $o){return $null}; return ($o | ConvertFrom-Json) }

$script:checks = @()
function Check($name,$ok,$detail){
  $script:checks += [pscustomobject]@{ 结论 = $(if($ok){'PASS'}else{'FAIL'}); 验收项 = $name; 实测 = $detail }
}

Write-Host "===== M1-S7 验收演示（批次 $stamp） ====="

# ① 建物料
$matCode = "S7-PROBE-$stamp"
$matBody = @{code=$matCode;name="S7验收探针物料-$stamp";unit='件';spec='S7';safetyStockQty=10;isActive=$true} | ConvertTo-Json -Compress
$r = Req 'POST' '/api/app/materials' $matBody
$matId = (J $r.body).data.id
Check '演示①-1 建物料' ($r.s -eq 201 -and $matId) "HTTP $($r.s)，id=$matId，code=$matCode"

# ② 建仓库
$whCode = "S7-WH-$stamp"
$r = Req 'POST' '/api/app/warehouses' (@{code=$whCode;name="S7验收仓-$stamp";location='验收区';isActive=$true} | ConvertTo-Json -Compress)
$whId = (J $r.body).data.id
Check '演示①-2 建仓库' ($r.s -eq 201 -and $whId) "HTTP $($r.s)，id=$whId，code=$whCode"

# ③ 建车间
$r = Req 'POST' '/api/app/workshops' (@{name="S7验收车间-$stamp";location='验收区'} | ConvertTo-Json -Compress)
$wsId = (J $r.body).data.id
Check '演示①-3 建车间' ($r.s -eq 201 -and $wsId) "HTTP $($r.s)，id=$wsId"

# ④ 建产线（挂到 ③ 的车间）
$r = Req 'POST' '/api/app/production-lines' (@{name="S7验收产线-$stamp";workshopId=$wsId} | ConvertTo-Json -Compress)
$lineId = (J $r.body).data.id
Check '演示①-4 建产线' ($r.s -eq 201 -and $lineId) "HTTP $($r.s)，id=$lineId，workshopId=$wsId"

# 复核车间→产线层级
$r = Req 'GET' "/api/app/production-lines?workshopId=$wsId&MaxResultCount=100" $null
$b = J $r.body
$hitLine = @($b.data.items) | Where-Object { $_.id -eq $lineId } | Select-Object -First 1
Check '演示①-4b 产线归属车间可查回' ($r.s -eq 200 -and $hitLine -and $hitLine.workshopId -eq $wsId) "HTTP $($r.s)，命中=$([bool]$hitLine)"

# ⑤ 建工艺路线（产品物料 = ① 的物料）
$r = Req 'POST' '/api/app/process-routes' (@{productMaterialId=$matId;name="S7验收工艺路线-$stamp";description='S7 验收演示'} | ConvertTo-Json -Compress)
$routeId = (J $r.body).data.id
Check '演示①-5 建工艺路线' ($r.s -eq 201 -and $routeId) "HTTP $($r.s)，id=$routeId，productMaterialId=$matId"

# ⑥ 工序三道
$stepNames = @('下料','机加工','检验')
$stepIds = @()
foreach($sn in $stepNames){
  $r = Req 'POST' "/api/app/process-routes/$routeId/steps" (@{stepName=$sn;standardHours=1.0} | ConvertTo-Json -Compress)
  $sid = (J $r.body).data.id
  $stepIds += $sid
  Check "演示①-6 建工序「$sn」" ($r.s -eq 201 -and $sid) "HTTP $($r.s)，id=$sid"
}
$r = Req 'GET' "/api/app/process-routes/$routeId/steps" $null
$steps = @((J $r.body).data.items)
Check '演示①-6b 工序子表回读3道' ($r.s -eq 200 -and $steps.Count -eq 3) "HTTP $($r.s)，工序数=$($steps.Count)"

# 完整链路回读：物料→路线→工序
$r = Req 'GET' "/api/app/process-routes/$routeId" $null
$route = (J $r.body).data
Check '演示①-7 路线回读产品物料一致' ($r.s -eq 200 -and $route.productMaterialId -eq $matId) "HTTP $($r.s)，productMaterialId=$($route.productMaterialId)"

# ② 物料编码重复
$r = Req 'POST' '/api/app/materials' $matBody
$err = J $r.body
$code = $null; $msg = $null
if($err.errors -and @($err.errors).Count -gt 0){ $code = @($err.errors)[0].code; $msg = @($err.errors)[0].message }
elseif($err.error){ $code = $err.error.code; $msg = $err.error.message }
Check '验收②-1 编码重复返回409' ($r.s -eq 409) "HTTP $($r.s)"
Check '验收②-2 错误码为 Mes:Material:CodeDuplicated' ($code -eq 'Mes:Material:CodeDuplicated') "code=$code"
Check '验收②-3 中文文案本地化' ($msg -like "*$matCode*") "message=$msg"

# 清理（保留数据供页面演示，不删除）

$script:checks | Format-Table -AutoSize -Wrap | Out-String -Width 200 | Write-Host
$p = ($script:checks | Where-Object { $_.结论 -eq 'PASS' }).Count
$f = ($script:checks | Where-Object { $_.结论 -eq 'FAIL' }).Count
Write-Host "PASS $p / FAIL $f"
Write-Host "批次号=$stamp；物料=$matCode；仓库=$whCode；车间/产线/路线名称均含该批次号"
if($f -gt 0){ exit 1 }
