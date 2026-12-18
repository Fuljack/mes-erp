
$ErrorActionPreference = 'Stop'
Add-Type @"
using System.Net;using System.Security.Cryptography.X509Certificates;
public class TrustAllX : ICertificatePolicy { public bool CheckValidationResult(ServicePoint sp, X509Certificate c, WebRequest r, int p){return true;} }
"@
[System.Net.ServicePointManager]::CertificatePolicy = New-Object TrustAllX
$base = 'https://localhost:44334'
$tok = (Invoke-RestMethod -Uri "$base/connect/token" -Method Post -Body @{grant_type='password';client_id='Mes_App';username='admin@abp.io';password='Mes@Dev2026!';scope='offline_access Mes'} -ContentType 'application/x-www-form-urlencoded').access_token
$H = @{Authorization="Bearer $tok";'Accept-Language'='zh-Hans'}
$script:rows = @()

function Add($id,$name,$ok,$detail){ $script:rows += [pscustomobject]@{id=$id;name=$name;ok=$ok;detail=$detail} }

function Req($m,$path,$body,$headers){
  $p = @{Uri="$base$path";Method=$m;UseBasicParsing=$true}
  if($headers){$p['Headers']=$headers}
  if($body){$p['Body']=[Text.Encoding]::UTF8.GetBytes($body);$p['ContentType']='application/json; charset=utf-8'}
  try{ $r = Invoke-WebRequest @p; return @{s=[int]$r.StatusCode; b=$r.Content} }
  catch [System.Net.WebException]{
    $resp = $_.Exception.Response
    if($resp){ $sr = New-Object IO.StreamReader($resp.GetResponseStream()); return @{s=[int]$resp.StatusCode; b=$sr.ReadToEnd()} }
    return @{s=0; b=$_.Exception.Message}
  }
}
function J($o){ if($o -eq $null -or $o -eq ''){return $null}; return ($o | ConvertFrom-Json) }

# ---------- 1.4.1 五资源端点调通 ----------
$wh = Req 'POST' '/api/app/warehouses' '{"code":"WH-S6-01","name":"S6回归仓"}' $H
$whBody = J $wh.b
$whId = $whBody.data.id
Add '1.4.1a' '仓库创建 201' ($wh.s -eq 201 -and $whId) "status=$($wh.s)"

$mat = Req 'POST' '/api/app/materials' ('{"code":"M-S6-001","name":"S6物料","unit":"件","spec":"HT250","safetyStockQty":10,"isActive":true,"defaultWarehouseId":"' + $whId + '"}') $H
$matBody = J $mat.b
$matId = $matBody.data.id
Add '1.4.1b' '物料创建 201' ($mat.s -eq 201 -and $matId) "status=$($mat.s)"

$matGet = Req 'GET' "/api/app/materials/$matId" $null $H
Add '1.4.1c' '物料详情 200' ($matGet.s -eq 200) "status=$($matGet.s)"

$matPut = Req 'PUT' "/api/app/materials/$matId" ('{"code":"M-S6-001","name":"S6物料-改","unit":"件","spec":"HT250","safetyStockQty":10,"isActive":true,"defaultWarehouseId":"' + $whId + '"}') $H
Add '1.4.1d' '物料修改 200' ($matPut.s -eq 200) "status=$($matPut.s)"

$ws = Req 'POST' '/api/app/workshops' '{"name":"S6车间"}' $H
$wsId = (J $ws.b).data.id
Add '1.4.1e' '车间创建 201' ($ws.s -eq 201 -and $wsId) "status=$($ws.s)"

$pl = Req 'POST' '/api/app/production-lines' ('{"name":"S6产线A","workshopId":"' + $wsId + '"}') $H
$plId = (J $pl.b).data.id
Add '1.4.1f' '产线创建 201' ($pl.s -eq 201 -and $plId) "status=$($pl.s)"

$rt = Req 'POST' '/api/app/process-routes' ('{"productMaterialId":"' + $matId + '","name":"S6工艺路线"}') $H
$rtBody = J $rt.b
$rtId = $rtBody.data.id
Add '1.4.1g' '工艺路线创建 201' ($rt.s -eq 201 -and $rtId) "status=$($rt.s)"

# ---------- 1.1.1 新增后列表首条 ----------
$l0 = Req 'GET' '/api/app/materials?MaxResultCount=1&SkipCount=0' $null $H
$l0b = J $l0.b
Add '1.1.1' '新增物料出现在列表首条（创建时间倒序）' ($l0b.data.items[0].id -eq $matId) "first=$($l0b.data.items[0].code)"

# ---------- 1.1.2 / 1.4.7 重复编码 ----------
$dup = Req 'POST' '/api/app/materials' '{"code":"M-S6-001","name":"重复编码物料","unit":"件","isActive":true}' $H
$dupB = J $dup.b
$dupCode = $dupB.error.code
if(-not $dupCode -and $dupB.errors){ $dupCode = $dupB.errors[0].code }
Add '1.1.2' '重复编码被拒绝（409）' ($dup.s -eq 409) "status=$($dup.s)"
Add '1.4.7' '重复编码 409 且 errors[0].code=Mes:Material:CodeDuplicated' ($dup.s -eq 409 -and $dupB.errors -and $dupB.errors[0].code -eq 'Mes:Material:CodeDuplicated') "实际结构=$($dup.b)"

$empty = Req 'POST' '/api/app/materials' '{"code":"","name":"空编码","unit":"件","isActive":true}' $H
$emptyB = J $empty.b
$emptyCode = $emptyB.error.code
if(-not $emptyCode -and $emptyB.errors){ $emptyCode = $emptyB.errors[0].code }
Add '1.4.7b' '空编码 400 且 code=Mes:Material:CodeRequired' ($empty.s -eq 400 -and $emptyCode -eq 'Mes:Material:CodeRequired') "status=$($empty.s) code=$emptyCode"

# ---------- 1.1.4 安全库存与默认仓库回显 ----------
$mat2 = Req 'POST' '/api/app/materials' ('{"code":"M-S6-002","name":"S6物料二","unit":"套","safetyStockQty":12.5,"isActive":true,"defaultWarehouseId":"' + $whId + '"}') $H
$mat2Id = (J $mat2.b).data.id
$mat2Get = J (Req 'GET' "/api/app/materials/$mat2Id" $null $H).b
Add '1.1.4' '安全库存与默认仓库保存并回显' ($mat2Get.data.safetyStockQty -eq 12.5 -and $mat2Get.data.defaultWarehouseId -eq $whId) "safety=$($mat2Get.data.safetyStockQty) wh=$($mat2Get.data.defaultWarehouseId)"

# ---------- 1.1.7 模糊搜索 ----------
$f = J (Req 'GET' '/api/app/materials?Filter=S6%E7%89%A9%E6%96%99' $null $H).b
Add '1.1.7' '按名称模糊搜索命中' ($f.data.totalCount -ge 2) "total=$($f.data.totalCount)"
$f0 = J (Req 'GET' '/api/app/materials' $null $H).b
Add '1.1.7b' '清空搜索后恢复全量' ($f0.data.totalCount -gt $f.data.totalCount) "all=$($f0.data.totalCount) filtered=$($f.data.totalCount)"

# ---------- 1.1.8 / 1.4.2 分页 ----------
$p1 = J (Req 'GET' '/api/app/materials?SkipCount=0&MaxResultCount=2' $null $H).b
$p2 = J (Req 'GET' '/api/app/materials?SkipCount=2&MaxResultCount=2' $null $H).b
Add '1.1.8' '分页总数不随翻页变化' ($p1.data.totalCount -eq $p2.data.totalCount -and $p1.data.page -eq 1 -and $p2.data.page -eq 2) "total=$($p1.data.totalCount) p1=$($p1.data.page) p2=$($p2.data.page)"
$p10 = J (Req 'GET' '/api/app/materials?SkipCount=10&MaxResultCount=10' $null $H).b
Add '1.4.2' '列表含 page/pageSize/totalCount/items，SkipCount=10&MaxResultCount=10 时 page=2' ($p10.data.page -eq 2 -and $p10.data.pageSize -eq 10 -and $null -ne $p10.data.totalCount -and ($p10.data.PSObject.Properties.Name -contains 'items')) "page=$($p10.data.page) pageSize=$($p10.data.pageSize) total=$($p10.data.totalCount)"

# ---------- 1.4.3 状态码 ----------
$delTmp = Req 'POST' '/api/app/materials' '{"code":"M-S6-DEL","name":"S6待删","unit":"件","isActive":true}' $H
$delTmpId = (J $delTmp.b).data.id
$delRes = Req 'DELETE' "/api/app/materials/$delTmpId" $null $H
Add '1.4.3' '新增201/修改200/删除204且无响应体' ($wh.s -eq 201 -and $matPut.s -eq 200 -and $delRes.s -eq 204 -and [string]::IsNullOrEmpty($delRes.b)) "del=$($delRes.s) body_len=$($delRes.b.Length)"

# ---------- 1.1.9 删除未引用物料 ----------
$after = J (Req 'GET' "/api/app/materials?Filter=M-S6-DEL" $null $H).b
Add '1.1.9' '删除未被引用物料成功且列表不再显示' ($delRes.s -eq 204 -and $after.data.totalCount -eq 0) "total=$($after.data.totalCount)"

# ---------- 1.2.1 / 1.2.3 / 1.2.2 / 1.2.4 工序 ----------
$st1 = Req 'POST' "/api/app/process-routes/$rtId/steps" '{"stepName":"下料","standardHours":1.5}' $H
$st1b = J $st1.b
$st2 = Req 'POST' "/api/app/process-routes/$rtId/steps" '{"stepName":"机加工","standardHours":2.5}' $H
$st3 = Req 'POST' "/api/app/process-routes/$rtId/steps" '{"stepName":"检验","standardHours":0.8,"sequenceNo":10}' $H
Add '1.2.1' '新建工艺路线可追加工序（201）' ($rt.s -eq 201 -and $st1.s -eq 201 -and $st2.s -eq 201) "route=$($rt.s) step1=$($st1.s)"
$stepsResp = Req 'GET' "/api/app/process-routes/$rtId/steps" $null $H
$steps = J $stepsResp.b
$seqs = @($steps.data.items | ForEach-Object { $_.sequenceNo })
$sorted = @($seqs | Sort-Object)
Add '1.2.2' '工序按 sequenceNo 升序返回' (($seqs -join ',') -eq ($sorted -join ',')) "seqs=$($seqs -join ',')"
Add '1.2.3' '标准工时支持小数（1.5 / 2.5）' ($steps.data.items[0].standardHours -eq 1.5 -and $steps.data.items[1].standardHours -eq 2.5) "h=$($steps.data.items[0].standardHours),$($steps.data.items[1].standardHours)"
$autoSeq = $steps.data.items | Where-Object { $_.stepName -eq '机加工' }
$given = $steps.data.items | Where-Object { $_.stepName -eq '检验' }
Add '1.2.4' '指定 sequenceNo 原样保存、不传取 max+1' ($given.sequenceNo -eq 10 -and $autoSeq.sequenceNo -eq 2) "auto=$($autoSeq.sequenceNo) given=$($given.sequenceNo)"
$dupSeq = Req 'POST' "/api/app/process-routes/$rtId/steps" '{"stepName":"重复序号","standardHours":1,"sequenceNo":10}' $H
$dupSeqB = J $dupSeq.b
$dupSeqCode = $dupSeqB.error.code
if(-not $dupSeqCode -and $dupSeqB.errors){ $dupSeqCode = $dupSeqB.errors[0].code }
Add '1.2.4b' '重复序号返回 400 且 code=Mes:ProcessStep:SequenceDuplicated' ($dupSeq.s -eq 400 -and $dupSeqCode -eq 'Mes:ProcessStep:SequenceDuplicated') "status=$($dupSeq.s) code=$dupSeqCode"

# ---------- 1.4.4 工序子路径 ----------
$old = Req 'GET' '/api/app/process-steps' $null $H
Add '1.4.4a' '/api/app/process-steps 不可达（404/405）' (@(404,405) -contains $old.s) "status=$($old.s)"
Add '1.4.4b' 'steps 子路径返回 data.items 且不含分页字段' ($stepsResp.s -eq 200 -and @($steps.data.items).Count -gt 0 -and ($steps.data.PSObject.Properties.Name -notcontains 'page')) "items=$(@($steps.data.items).Count) hasPage=$($steps.data.PSObject.Properties.Name -contains 'page')"

# ---------- 1.1.10 删除被引用物料 ----------
$delRef = Req 'DELETE' "/api/app/materials/$matId" $null $H
$delRefB = J $delRef.b
$delRefCode = $delRefB.error.code
if(-not $delRefCode -and $delRefB.errors){ $delRefCode = $delRefB.errors[0].code }
Add '1.1.10' '删除被工艺路线引用的物料被拒绝 409 + Mes:Material:InUse' ($delRef.s -eq 409 -and $delRefCode -eq 'Mes:Material:InUse') "status=$($delRef.s) code=$delRefCode"

# ---------- 1.4.5 未认证 ----------
$na = Req 'GET' '/api/app/materials' $null $null
$naB = J $na.b
Add '1.4.5' '未带 Token 返回 401 且统一包装（success=false, errors 非空）' ($na.s -eq 401 -and $naB.success -eq $false -and $naB.errors.Count -gt 0) "status=$($na.s) wrapped=$($naB.success)"

# ---------- 1.4.8 不存在 id ----------
$nf = Req 'GET' '/api/app/materials/00000000-0000-0000-0000-000000000001' $null $H
Add '1.4.8' '查询不存在 id 返回 404' ($nf.s -eq 404) "status=$($nf.s)"

# ---------- 1.4.9 非法排序 ----------
$bad = Req 'GET' '/api/app/materials?Sorting=foo%20asc' $null $H
$badB = J $bad.b
$badText = $bad.b
Add '1.4.9' '非法 Sorting 返回 400 且提示「不支持的排序字段：foo」' ($bad.s -eq 400 -and $badText -match '不支持的排序字段') "status=$($bad.s) body=$badText"

# ---------- 1.4.10 本地化文案与占位 ----------
$dupZh = Req 'POST' '/api/app/materials' '{"code":"M-S6-001","name":"重复编码物料","unit":"件","isActive":true}' $H
$hasPlaceholder = $dupZh.b -match '\{code\}|\{0\}'
$isZh = $dupZh.b -match '物料编码'
Add '1.4.10' '错误文案中文本地化且占位已替换（无 {code} 残留）' ($isZh -and -not $hasPlaceholder) "zh=$isZh placeholder=$hasPlaceholder body=$($dupZh.b)"

# ---------- 1.4.11 枚举字符串 ----------
$enum1 = Req 'POST' '/api/app/materials' '{"code":"M-S6-ENUM1","name":"枚举物料一","unit":"件","category":"FinishedGood","isActive":true}' $H
$enum1B = J $enum1.b
$enum2 = Req 'POST' '/api/app/materials' '{"code":"M-S6-ENUM2","name":"枚举物料二","unit":"件","category":2,"isActive":true}' $H
$enum2B = J $enum2.b
$enum1Id = $enum1B.data.id
$enum2Id = $enum2B.data.id
Add '1.4.11a' 'POST category 传字符串/数字均 201 且回显枚举名' ($enum1.s -eq 201 -and $enum1B.data.category -eq 'FinishedGood' -and $enum2.s -eq 201 -and $enum2B.data.category -eq 'FinishedGood') "s1=$($enum1.s) c1=$($enum1B.data.category) s2=$($enum2.s) c2=$($enum2B.data.category)"
$enumPut = Req 'PUT' "/api/app/materials/$enum1Id" '{"code":"M-S6-ENUM1","name":"枚举物料一","unit":"件","category":"SemiFinished","isActive":true}' $H
$enumPutB = J $enumPut.b
Add '1.4.11b' 'PUT category 传字符串 200 且回显 SemiFinished' ($enumPut.s -eq 200 -and $enumPutB.data.category -eq 'SemiFinished') "status=$($enumPut.s) c=$($enumPutB.data.category)"
$enumBad1 = Req 'POST' '/api/app/materials' '{"code":"M-S6-ENUM3","name":"非法枚举","unit":"件","category":"NotAValidValue","isActive":true}' $H
$enumBad2 = Req 'POST' '/api/app/materials' '{"code":"M-S6-ENUM4","name":"非法枚举2","unit":"件","category":99,"isActive":true}' $H
Add '1.4.11c' '非法枚举值返回 400' ($enumBad1.s -eq 400 -and $enumBad2.s -eq 400) "s1=$($enumBad1.s) s2=$($enumBad2.s)"
$listCat = J (Req 'GET' "/api/app/materials/$enum2Id" $null $H).b
Add '1.4.11d' '详情 category 返回枚举名字符串' ($listCat.data.category -eq 'FinishedGood') "category=$($listCat.data.category)"

# ---------- 1.3.2 / 1.3.3 车间与产线 ----------
$plListResp = Req 'GET' "/api/app/production-lines?WorkshopId=$wsId" $null $H
$plList = J $plListResp.b
$inWs = @($plList.data.items | Where-Object { $_.workshopId -eq $wsId })
Add '1.3.2' '新建产线归属车间可见' ($plListResp.s -eq 200 -and @($inWs).Count -ge 1) "count=$(@($inWs).Count)"
$allPl = J (Req 'GET' '/api/app/production-lines' $null $H).b
$other = @($allPl.data.items | Where-Object { $_.workshopId -ne $wsId })
Add '1.3.3' '按车间筛选产线只含该车间产线' ($plList.data.totalCount -eq $inWs.Count -and $allPl.data.totalCount -ge $plList.data.totalCount) "filtered=$($plList.data.totalCount) all=$($allPl.data.totalCount) otherInFilter=$($other.Count)"

# ---------- 1.4.1h 清理与删除端点 ----------
$delRoute = Req 'DELETE' "/api/app/process-routes/$rtId" $null $H
$delPl = Req 'DELETE' "/api/app/production-lines/$plId" $null $H
$delWs = Req 'DELETE' "/api/app/workshops/$wsId" $null $H
Add '1.4.1h' '路线/产线/车间删除端点 204' ($delRoute.s -eq 204 -and $delPl.s -eq 204 -and $delWs.s -eq 204) "route=$($delRoute.s) pl=$($delPl.s) ws=$($delWs.s)"

$delM1 = Req 'DELETE' "/api/app/materials/$matId" $null $H
$delM2 = Req 'DELETE' "/api/app/materials/$mat2Id" $null $H
$delE1 = Req 'DELETE' "/api/app/materials/$enum1Id" $null $H
$delE2 = Req 'DELETE' "/api/app/materials/$enum2Id" $null $H
$delWh = Req 'DELETE' "/api/app/warehouses/$whId" $null $H
Add '1.4.1i' '释放引用后物料与仓库删除 204' ($delM1.s -eq 204 -and $delM2.s -eq 204 -and $delE1.s -eq 204 -and $delE2.s -eq 204 -and $delWh.s -eq 204) "m=$($delM1.s),$($delM2.s) e=$($delE1.s),$($delE2.s) wh=$($delWh.s)"

"==== RESULT ===="
$pass = @($script:rows | Where-Object {$_.ok}).Count
$fail = @($script:rows | Where-Object {-not $_.ok}).Count
foreach($r in $script:rows){ "{0} {1} | {2} | {3}" -f $(if($r.ok){'PASS'}else{'FAIL'}), $r.id, $r.name, $r.detail }
"TOTAL=$($script:rows.Count) PASS=$pass FAIL=$fail"
