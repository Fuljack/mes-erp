<#
  M1 演示数据 mock 脚本（幂等）
  决策口径：演示数据不落地 IDataSeedContributor 种子代码，改由本脚本经 API 幂等造数，
            依据「M1-S6 遗留项处置」（2026-12-18），详见《模块化开发步骤确认.md》对应条目。
  前置：Mes.HttpApi.Host 已启动（默认 https://localhost:44334），管理员账号可登录。
  用法：powershell -ExecutionPolicy Bypass -File scripts\mock\m1-demo-data.ps1
  幂等：按仓库编码、物料编码、车间/产线/路线名称匹配，已存在则复用，不重复插入。
#>
$ErrorActionPreference = 'Stop'
Add-Type @"
using System.Net;using System.Security.Cryptography.X509Certificates;
public class TrustAllMock : ICertificatePolicy { public bool CheckValidationResult(ServicePoint sp, X509Certificate c, WebRequest r, int p){return true;} }
"@
[System.Net.ServicePointManager]::CertificatePolicy = New-Object TrustAllMock
$base = 'https://localhost:44334'
$user = 'admin@abp.io'
$pass = 'Mes@Dev2026!'

$tok = (Invoke-RestMethod -Uri "$base/connect/token" -Method Post -Body @{grant_type='password';client_id='Mes_App';username=$user;password=$pass;scope='offline_access Mes'} -ContentType 'application/x-www-form-urlencoded').access_token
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
function Items($path){ $r = Req 'GET' $path $null; $b = J $r.body; if($b.data.items){return @($b.data.items)}; return @() }

$script:rows = @()
function Log($kind,$type,$key,$id){ $script:rows += [pscustomobject]@{kind=$kind;type=$type;key=$key;id=$id} }

# ---------- 仓库 ----------
$warehouses = Items '/api/app/warehouses?MaxResultCount=1000&SkipCount=0'
function EnsureWarehouse($code,$name,$location){
  $hit = $script:warehouses | Where-Object { $_.code -eq $code } | Select-Object -First 1
  if($hit){ Log 'reuse' '仓库' "$code $name" $hit.id; return $hit.id }
  $r = Req 'POST' '/api/app/warehouses' (@{code=$code;name=$name;location=$location;isActive=$true} | ConvertTo-Json -Compress)
  if(-not $r.done){ throw "仓库 $code 创建失败：$($r.s) $($r.body)" }
  $id = (J $r.body).data.id
  Log 'create' '仓库' "$code $name" $id
  return $id
}
$whRaw = EnsureWarehouse 'RM-WH-01' '原料仓' 'A栋1层'
$whFg  = EnsureWarehouse 'FG-WH-01' '成品仓' 'B栋2层'

# ---------- 车间 ----------
$workshops = Items '/api/app/workshops?MaxResultCount=1000&SkipCount=0'
function EnsureWorkshop($name,$location){
  $hit = $script:workshops | Where-Object { $_.name -eq $name } | Select-Object -First 1
  if($hit){ Log 'reuse' '车间' $name $hit.id; return $hit.id }
  $r = Req 'POST' '/api/app/workshops' (@{name=$name;location=$location} | ConvertTo-Json -Compress)
  if(-not $r.done){ throw "车间 $name 创建失败：$($r.s) $($r.body)" }
  $id = (J $r.body).data.id
  Log 'create' '车间' $name $id
  return $id
}
$wsMachining = EnsureWorkshop '机加一车间' 'B栋1层'
$wsAssembly  = EnsureWorkshop '组装车间' 'A栋1层'

# ---------- 产线 ----------
$lines = Items '/api/app/production-lines?MaxResultCount=1000&SkipCount=0'
function EnsureLine($name,$workshopId){
  $hit = $script:lines | Where-Object { $_.name -eq $name -and $_.workshopId -eq $workshopId } | Select-Object -First 1
  if($hit){ Log 'reuse' '产线' $name $hit.id; return $hit.id }
  $r = Req 'POST' '/api/app/production-lines' (@{name=$name;workshopId=$workshopId} | ConvertTo-Json -Compress)
  if(-not $r.done){ throw "产线 $name 创建失败：$($r.s) $($r.body)" }
  $id = (J $r.body).data.id
  Log 'create' '产线' $name $id
  return $id
}
$null = EnsureLine '机加一线' $wsMachining
$null = EnsureLine '机加二线' $wsMachining
$null = EnsureLine '组装一线' $wsAssembly

# ---------- 物料 ----------
$materials = Items '/api/app/materials?MaxResultCount=1000&SkipCount=0'
function EnsureMaterial($code,$name,$unit,$spec,$safety,$defaultWh,$active){
  $hit = $script:materials | Where-Object { $_.code -eq $code } | Select-Object -First 1
  if($hit){ Log 'reuse' '物料' "$code $name" $hit.id; return $hit.id }
  $body = @{code=$code;name=$name;unit=$unit;spec=$spec;safetyStockQty=$safety;defaultWarehouseId=$defaultWh;isActive=$active} | ConvertTo-Json -Compress
  $r = Req 'POST' '/api/app/materials' $body
  if(-not $r.done){ throw "物料 $code 创建失败：$($r.s) $($r.body)" }
  $id = (J $r.body).data.id
  Log 'create' '物料' "$code $name" $id
  return $id
}
$null = EnsureMaterial 'RM-AL-001' '铝合金外壳毛坯' '件' '6061-T6' 200 $whRaw $true
$null = EnsureMaterial 'RM-BOARD-001' '主控电路板' '块' '4层板' 100 $whRaw $true
$null = EnsureMaterial 'SF-CASE-01' '外壳组件' '件' '组件' 50 $whRaw $true
$ctrlId = EnsureMaterial 'SF-CONTROLLER-01' '成品控制器' '台' '标机' 20 $whFg $true

# ---------- 工艺路线 + 工序 ----------
$routes = Items '/api/app/process-routes?MaxResultCount=1000&SkipCount=0'
$routeName = '成品控制器-主工艺路线'
$route = $script:routes | Where-Object { $_.name -eq $routeName } | Select-Object -First 1
if($route){ Log 'reuse' '工艺路线' $routeName $route.id; $routeId = $route.id }
else{
  $body = @{productMaterialId=$ctrlId;name=$routeName;description='演示用主工艺路线：贴片-装配-测试'} | ConvertTo-Json -Compress
  $r = Req 'POST' '/api/app/process-routes' $body
  if(-not $r.done){ throw "工艺路线创建失败：$($r.s) $($r.body)" }
  $routeId = (J $r.body).data.id
  Log 'create' '工艺路线' $routeName $routeId
}

$steps = Items "/api/app/process-routes/$routeId/steps"
function EnsureStep($name,$hours){
  $hit = $script:steps | Where-Object { $_.stepName -eq $name } | Select-Object -First 1
  if($hit){ Log 'reuse' '工序' $name $hit.id; return }
  $body = @{stepName=$name;standardHours=$hours} | ConvertTo-Json -Compress
  $r = Req 'POST' "/api/app/process-routes/$routeId/steps" $body
  if(-not $r.done){ throw "工序 $name 创建失败：$($r.s) $($r.body)" }
  Log 'create' '工序' $name (J $r.body).data.id
}
EnsureStep 'SMT 贴片' 0.5
EnsureStep '整机装配' 1.5
EnsureStep '功能测试' 0.75

Write-Host ''
Write-Host '===== M1 演示数据 mock 结果 ====='
$script:rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
$c = ($script:rows | Where-Object { $_.kind -eq 'create' }).Count
$u = ($script:rows | Where-Object { $_.kind -eq 'reuse' }).Count
Write-Host "新增 $c 条，复用 $u 条（幂等）"
