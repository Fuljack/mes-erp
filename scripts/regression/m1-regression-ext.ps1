$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$Base = 'https://localhost:44334'
$script:pass = 0
$script:fail = 0

function Check([string]$id, [bool]$ok, [string]$detail) {
  if ($ok) { $script:pass++; "PASS $id $detail" } else { $script:fail++; "FAIL $id $detail" }
}

function Get-Token([string]$user, [string]$pwd) {
  $body = "grant_type=password&client_id=Mes_App&username=$([uri]::EscapeDataString($user))&password=$([uri]::EscapeDataString($pwd))&scope=offline_access%20Mes"
  (Invoke-RestMethod -Uri "$Base/connect/token" -Method Post -Body $body -ContentType 'application/x-www-form-urlencoded').access_token
}

function Call([string]$method, [string]$path, $token, $body) {
  $h = @{ Accept = 'application/json' }
  if ($token) { $h['Authorization'] = "Bearer $token" }
  $p = @{ Uri = "$Base$path"; Method = $method; Headers = $h; UseBasicParsing = $true }
  if ($null -ne $body) { $p['Body'] = ($body | ConvertTo-Json -Depth 6); $p['ContentType'] = 'application/json' }
  try {
    $r = Invoke-WebRequest @p
    @{ s = [int]$r.StatusCode; b = $r.Content }
  } catch {
    $resp = $_.Exception.Response
    if ($resp) {
      $sr = New-Object IO.StreamReader($resp.GetResponseStream())
      @{ s = [int]$resp.StatusCode; b = $sr.ReadToEnd() }
    } else { @{ s = 0; b = $_.Exception.Message } }
  }
}

$t = Get-Token 'admin@abp.io' 'Mes@Dev2026!'

# 1.3.1 车间列表展示需求文档口径的种子车间
$ws = Call 'GET' '/api/app/workshops?MaxResultCount=50' $t $null
$names = @()
if ($ws.s -eq 200) { $names = @((($ws.b | ConvertFrom-Json).data.items) | ForEach-Object { $_.name }) }
Check '1.3.1a' ($names -contains '机加一车间') "车间列表含机加一车间 names=[$($names -join ',')]"
Check '1.3.1b' ($names -contains '组装车间') '车间列表含组装车间'

# 1.3.3 按车间筛选产线
$j1 = ((($ws.b | ConvertFrom-Json).data.items) | Where-Object { $_.name -eq '机加一车间' })
if ($j1) {
  $pl = Call 'GET' "/api/app/production-lines?WorkshopId=$($j1.id)&MaxResultCount=50" $t $null
  $ok = $false
  if ($pl.s -eq 200) {
    $items = ($pl.b | ConvertFrom-Json).data.items
    $ok = ($items.Count -ge 1) -and (@($items | Where-Object { $_.workshopId -ne $j1.id }).Count -eq 0)
  }
  Check '1.3.3b' $ok "按机加一车间筛选产线均属该车间"
}

# 1.4.6 缺少权限的账号调用新增物料返回 403 且统一包装
$userName = 's6noperm'
$pwd = 'NoPerm@2026!'
$existed = Call 'GET' "/api/identity/users?Filter=$userName&MaxResultCount=10" $t $null
if ($existed.s -eq 200) {
  foreach ($u in ($existed.b | ConvertFrom-Json).data.items) {
    if ($u.userName -eq $userName) { Call 'DELETE' "/api/identity/users/$($u.id)" $t $null | Out-Null }
  }
}
$created = Call 'POST' '/api/identity/users' $t @{ userName = $userName; email = "$userName@abp.io"; password = $pwd; isActive = $true; roleNames = @() }
$uid = $null
if ($created.s -in 200, 201) { $uid = ((($created.b | ConvertFrom-Json).data).id) }

if ($uid) {
  $np = $null
  try { $np = Get-Token $userName $pwd } catch { $np = $null }
  if ($np) {
    $r = Call 'POST' '/api/app/materials' $np @{ code = 'M-S6-NOPERM'; name = '无权限物料'; unit = '件'; isActive = $true }
    $payload = $null
    try { $payload = $r.b | ConvertFrom-Json } catch { }
    $ok = ($r.s -eq 403) -and ($payload.success -eq $false) -and (@($payload.errors).Count -ge 1)
    Check '1.4.6' $ok "无权限新增物料 status=$($r.s) 统一包装=$($null -ne $payload)"
  } else {
    Check '1.4.6' $false '无权限账号登录失败'
  }
  Call 'DELETE' "/api/identity/users/$uid" $t $null | Out-Null
} else {
  Check '1.4.6' $false "创建无权限账号失败 status=$($created.s)"
}

"TOTAL=$($script:pass + $script:fail) PASS=$($script:pass) FAIL=$($script:fail)"

