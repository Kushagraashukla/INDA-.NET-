<#
.SYNOPSIS
    Fills an EMPTY demonstration database with fictitious data, entirely through the public API.

.DESCRIPTION
    DEMONSTRATION DATA ONLY. Every person, unit, item and number created here is invented and is
    labelled "(Demo)". Nothing is written to the database directly: the script calls the same REST
    API as the desktop client, so every business rule, approval rule and audit entry applies.

    Run it against a separate demonstration database, never against real data:

        $env:Database__Path = 'E:\DevTemp\inventory-demo\inventory.db'
        dotnet run --project src\Inventory.Api      # Development environment: may create the DB
        .\tools\demo\Seed-DemoData.ps1 -DataFolder 'E:\DevTemp\inventory-demo'

    Kote SOP controls apply: receipts, issues, returns and transfers carry an authority and a voucher reference, and receipts,
    issues and returns are acknowledged by the receiving party before they are sent.

    Accounts created (demonstration passwords — change or discard the database after the demo):
        admin        / Demo-Admin-2026     setup administrator (configuration only)
        store.clerk  / Demo-Clerk-2026     storekeeper: receives, issues, returns (maker)
        qm.officer   / Demo-QM-2026        quartermaster: approves (checker), reports
        co.viewer    / Demo-View-2026      senior officer: oversight, approvals, reports
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $DataFolder,
    [string] $BaseUrl = 'http://127.0.0.1:5080'
)

$ErrorActionPreference = 'Stop'
$script:Token = $null

function Invoke-Api([string] $Method, [string] $Path, $Body = $null, [switch] $Anonymous) {
    $headers = @{}
    if ($script:Token -and -not $Anonymous) { $headers['Authorization'] = "Bearer $script:Token" }
    $params = @{ Method = $Method; Uri = "$BaseUrl/$Path"; Headers = $headers; ContentType = 'application/json; charset=utf-8'; UseBasicParsing = $true }
    if ($null -ne $Body) { $params['Body'] = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 10 -Compress)) }
    elseif ($Method -in 'POST', 'PUT') { $params['Body'] = '{}' }
    try {
        $response = Invoke-WebRequest @params
        if ($response.Content) { return [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray()) | ConvertFrom-Json }
    }
    catch {
        $detail = "$([int]$_.Exception.Response.StatusCode)"
        try { $detail += " " + (New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())).ReadToEnd() } catch { $detail += " $($_.ErrorDetails.Message)" }
        throw "API $Method $Path failed: $detail"
    }
}

function Connect-As([string] $Username, [string] $Password, [string] $NewPassword = $null) {
    $script:Token = $null
    $login = Invoke-Api POST 'api/session' @{ username = $Username; password = $Password } -Anonymous
    $script:Token = $login.token
    if ($login.mustChangePassword -and $NewPassword) {
        Invoke-Api POST 'api/session/password' @{ currentPassword = $Password; newPassword = $NewPassword } | Out-Null
    }
    return $login.userId
}

function When([double] $HoursAgo) { (Get-Date).ToUniversalTime().AddHours(-$HoursAgo).ToString('o') }

Write-Host '== Demonstration data (fictitious) ==' -ForegroundColor Cyan

# ---------------------------------------------------------------- setup
$status = Invoke-Api GET 'api/setup' -Anonymous
if (-not $status.setupPending) { throw 'This database is already set up. Use an empty demonstration database.' }
$setupToken = (Get-Content (Join-Path $DataFolder 'setup-token.txt') -Raw).Trim()
$today = (Get-Date).Date
$setup = Invoke-Api POST 'api/setup' @{
    setupToken = $setupToken; rootLevelCode = 'BDE'; rootLevelName = 'Brigade'; rootUnitCode = 'DEMO-BDE'; rootUnitName = 'Demonstration Brigade'
    administratorUsername = 'admin'; administratorDisplayName = 'System Administrator (Demo)'; administratorPassword = 'Demo-Admin-2026'
    accountingStartDate = $today.AddDays(-60).ToString('yyyy-MM-dd'); firstPeriodEndDate = $today.AddDays(120).ToString('yyyy-MM-dd')
} -Anonymous
$brigade = $setup.rootUnitId
Write-Host '  setup complete'

Connect-As 'admin' 'Demo-Admin-2026' | Out-Null

# ---------------------------------------------------------------- organization
# Brigade (installation top) > 3 battalions > 6 companies > 3 platoons: the current demonstration configuration only;
# levels, rules and counts are ordinary organization data an administrator changes, not limits in the database.
$levels = Invoke-Api GET 'api/organization/level-types'
$bdeLevel = ($levels | Where-Object levelCode -eq 'BDE').id
$bnLevel = (Invoke-Api POST 'api/organization/level-types' @{ levelCode = 'BN'; name = 'Battalion'; nameLocal = 'बटालियन'; rankOrder = 2 }).id
$coyLevel = (Invoke-Api POST 'api/organization/level-types' @{ levelCode = 'COY'; name = 'Company'; nameLocal = 'कंपनी'; rankOrder = 3 }).id
$plLevel = (Invoke-Api POST 'api/organization/level-types' @{ levelCode = 'PL'; name = 'Platoon'; nameLocal = 'प्लाटून'; rankOrder = 4 }).id
Invoke-Api POST 'api/organization/level-rules' @{ parentLevelTypeId = $bdeLevel; childLevelTypeId = $bnLevel } | Out-Null
Invoke-Api POST 'api/organization/level-rules' @{ parentLevelTypeId = $bnLevel; childLevelTypeId = $coyLevel } | Out-Null
Invoke-Api POST 'api/organization/level-rules' @{ parentLevelTypeId = $coyLevel; childLevelTypeId = $plLevel } | Out-Null
function Add-Unit($level, $parent, $code, $name, $short) { (Invoke-Api POST 'api/organization/units' @{ levelTypeId = $level; parentUnitId = $parent; unitCode = $code; name = $name; shortName = $short }).id }
$root = Add-Unit $bnLevel $brigade 'DEMO-BN' 'Demonstration Battalion' '1 Bn'
$aCoy = (Invoke-Api POST 'api/organization/units' @{ levelTypeId = $coyLevel; parentUnitId = $root; unitCode = 'DEMO-A'; name = 'Alpha Company'; shortName = 'A Coy'; nameLocal = 'अल्फा कंपनी' }).id
$bCoy = (Invoke-Api POST 'api/organization/units' @{ levelTypeId = $coyLevel; parentUnitId = $root; unitCode = 'DEMO-B'; name = 'Bravo Company'; shortName = 'B Coy'; nameLocal = 'ब्रावो कंपनी' }).id
$aPlatoons = @()
$companyNames = 'Alpha', 'Bravo', 'Charlie', 'Delta', 'Echo', 'Foxtrot'
$battalions = @(, @($root, 'DEMO-BN', '1 Bn'))
foreach ($n in 2..3) { $battalions += ,@((Add-Unit $bnLevel $brigade "DEMO-BN$n" "Demonstration Battalion $n" "$n Bn"), "DEMO-BN$n", "$n Bn") }
foreach ($bn in $battalions) {
    foreach ($i in 0..5) {
        $code = "$($bn[1])-$($companyNames[$i][0])"
        $coy = if ($bn[0] -eq $root -and $i -eq 0) { $aCoy } elseif ($bn[0] -eq $root -and $i -eq 1) { $bCoy } else { Add-Unit $coyLevel $bn[0] $code "$($companyNames[$i]) Company, $($bn[2])" "$($companyNames[$i][0]) Coy" }
        foreach ($p in 1..3) { $pl = Add-Unit $plLevel $coy "$code-P$p" "No $p Platoon" "$p Pl"; if ($coy -eq $aCoy) { $aPlatoons += $pl } }
    }
}
$locMain = (Invoke-Api POST 'api/organization/locations' @{ locationCode = 'BLDG-01'; name = 'Main Store Building'; responsibleUnitId = $root }).id
$locA = (Invoke-Api POST 'api/organization/locations' @{ locationCode = 'BLDG-07'; name = 'Alpha Company Lines'; responsibleUnitId = $aCoy }).id
$qm = (Invoke-Api POST 'api/organization/appointments' @{ unitId = $root; appointmentCode = 'QM'; title = 'Quartermaster'; titleLocal = 'क्वार्टरमास्टर' }).id
$cqms = (Invoke-Api POST 'api/organization/appointments' @{ unitId = $aCoy; appointmentCode = 'CQMS'; title = 'Company Quartermaster' }).id
$mainStore = (Invoke-Api POST 'api/organization/stores' @{ storeCode = 'BN-MAIN'; name = 'Battalion Main Store'; unitId = $root; locationId = $locMain; custodianAppointmentId = $qm }).id
$aStore = (Invoke-Api POST 'api/organization/stores' @{ storeCode = 'A-COY'; name = 'Alpha Company Store'; unitId = $aCoy; locationId = $locA; custodianAppointmentId = $cqms }).id
Write-Host '  organization: brigade, 3 battalions, 18 companies, 54 platoons, 2 stores'

# ---------------------------------------------------------------- lookup values
function Add-Value($list, $code, $name, $local, $order) { (Invoke-Api POST 'api/admin/lookup-values' @{ listCode = $list; valueCode = $code; name = $name; nameLocal = $local; sortOrder = $order }).id }
$ranks = @{}
$order = 10
foreach ($r in @(@('SEP', 'Sepoy', 'सिपाही'), @('LNK', 'Lance Naik', 'लांस नायक'), @('NK', 'Naik', 'नायक'), @('HAV', 'Havildar', 'हवलदार'), @('NB_SUB', 'Naib Subedar', 'नायब सूबेदार'), @('CAPT', 'Captain', 'कप्तान'), @('MAJ', 'Major', 'मेजर'))) {
    $ranks[$r[0]] = Add-Value 'RANK' $r[0] $r[1] $r[2] $order; $order += 10
}
Add-Value 'DEFECT_TYPE' 'OPTICAL' 'Optical fault' 'ऑप्टिकल खराबी' 10 | Out-Null
Add-Value 'DEFECT_TYPE' 'ELECTRICAL' 'Electrical fault' 'विद्युत खराबी' 20 | Out-Null
Add-Value 'DEFECT_TYPE' 'PHYSICAL' 'Physical damage' 'भौतिक क्षति' 30 | Out-Null
$each = ((Invoke-Api GET 'api/lookups') | Where-Object listCode -eq 'UNIT_OF_MEASURE').values | Where-Object valueCode -eq 'EA' | Select-Object -ExpandProperty id

# ---------------------------------------------------------------- catalogue
function Add-Category($code, $name, $local, $parent, $order) { (Invoke-Api POST 'api/catalogue/categories' @{ categoryCode = $code; name = $name; nameLocal = $local; parentCategoryId = $parent; sortOrder = $order }).id }
$catPersonal = Add-Category 'PERS' 'Personal equipment' 'व्यक्तिगत उपकरण' $null 10
$catSignal = Add-Category 'SIG' 'Signal equipment' 'संचार उपकरण' $null 20
$catOptical = Add-Category 'OPT' 'Optical instruments' 'प्रकाशीय उपकरण' $null 30
$catField = Add-Category 'FLD' 'Field stores' 'क्षेत्र भंडार' $null 40
$catBattery = Add-Category 'BAT' 'Batteries' 'बैटरी' $catField 10
function Add-Item($cat, $code, $name, $local, $mode, $lot, $consumable, $controlled) {
    (Invoke-Api POST 'api/catalogue/item-types' @{ categoryId = $cat; itemCode = $code; nomenclature = $name; nomenclatureLocal = $local; trackingModeCode = $mode
            isLotTracked = $lot; isConsumable = $consumable; requiresCaseReturn = $false; unitOfMeasureValueId = $each; isControlled = $controlled }).id
}
# Configurable classification (demonstration records only; administrators add the unit's approved categories and models).
$catClothing = Add-Category 'CLO' 'Clothing and protective equipment' 'वस्त्र और सुरक्षा उपकरण' $null 5
$catHelmets = Add-Category 'HLM' 'Helmets' 'हेलमेट' $catClothing 10
$catLong = Add-Category 'LFA' 'Long firearms' 'लंबी आग्नेयास्त्र' $null 50
$catRifles = Add-Category 'RFL' 'Rifles' 'राइफ़ल' $catLong 10
$catShort = Add-Category 'SFA' 'Short firearms' 'लघु आग्नेयास्त्र' $null 60
$catGrenade = Add-Category 'GRN' 'Grenades' 'ग्रेनेड' $null 70
$catExplosive = Add-Category 'EXP' 'Explosive and controlled stores' 'विस्फोटक और नियंत्रित भंडार' $null 80
$catOther = Add-Category 'OTH' 'Other authorised equipment' 'अन्य अधिकृत उपकरण' $null 90
$helmet = Add-Item $catHelmets 'PE-HLM-01' 'Helmet, combat (Demo)' 'हेलमेट (डेमो)' 'QUANTITY' $false $false $false
$bottle = Add-Item $catPersonal 'PE-WTR-02' 'Water bottle, 1 litre (Demo)' 'पानी की बोतल (डेमो)' 'QUANTITY' $false $false $false
$jacket = Add-Item $catPersonal 'PE-JKT-03' 'Jacket, cold weather (Demo)' 'ठंड की जैकेट (डेमो)' 'QUANTITY' $false $false $false
$radio = Add-Item $catSignal 'SG-RAD-11' 'Radio set, handheld (Demo)' 'हैंडहेल्ड रेडियो (डेमो)' 'SERIALIZED' $false $false $false
$binocular = Add-Item $catOptical 'OP-BIN-21' 'Binocular 7x50 (Demo)' 'दूरबीन 7x50 (डेमो)' 'SERIALIZED' $false $false $false
$torch = Add-Item $catField 'FS-TRC-31' 'Torch, LED (Demo)' 'एलईडी टॉर्च (डेमो)' 'QUANTITY' $false $false $false
$battery = Add-Item $catBattery 'FS-BAT-32' 'Battery, AA (Demo)' 'बैटरी AA (डेमो)' 'QUANTITY' $true $true $false
Write-Host '  catalogue: 5 categories, 7 item types'

# ---------------------------------------------------------------- inspection schedules (maintenance configuration)
$optCheck = (Invoke-Api POST 'api/maintenance/inspection-types' @{ typeCode = 'OPT-6M'; name = 'Six-monthly optics check'; frequencyMonths = 6 }).id
$sigCheck = (Invoke-Api POST 'api/maintenance/inspection-types' @{ typeCode = 'SIG-3M'; name = 'Quarterly radio check'; frequencyMonths = 3 }).id
$optTemplate = (Invoke-Api POST 'api/maintenance/templates' @{ templateCode = 'OPT-CL'; inspectionTypeId = $optCheck; itemCategoryId = $catOptical; name = 'Optics checklist' }).id
foreach ($q in @(@('Lenses clean and free of fungus', 'PASS_FAIL', $true), @('Focus moves smoothly', 'PASS_FAIL', $true), @('Strap and case serviceable', 'PASS_FAIL_NA', $false), @('Observations', 'TEXT', $false))) {
    Invoke-Api POST "api/maintenance/templates/$optTemplate/items" @{ parameterText = $q[0]; responseTypeCode = $q[1]; isMandatory = $q[2] } | Out-Null
}
Invoke-Api POST "api/maintenance/templates/$optTemplate/activate" @{ effectiveFrom = $today.AddDays(-30).ToString('yyyy-MM-dd') } | Out-Null
$sigTemplate = (Invoke-Api POST 'api/maintenance/templates' @{ templateCode = 'SIG-CL'; inspectionTypeId = $sigCheck; itemCategoryId = $catSignal; name = 'Radio checklist' }).id
foreach ($q in @(@('Powers on and transmits', 'PASS_FAIL', $true), @('Battery contacts clean', 'PASS_FAIL', $true))) {
    Invoke-Api POST "api/maintenance/templates/$sigTemplate/items" @{ parameterText = $q[0]; responseTypeCode = $q[1]; isMandatory = $q[2] } | Out-Null
}
Invoke-Api POST "api/maintenance/templates/$sigTemplate/activate" @{ effectiveFrom = $today.AddDays(-30).ToString('yyyy-MM-dd') } | Out-Null
Invoke-Api POST 'api/maintenance/schedules' @{ inspectionTypeId = $optCheck; unitId = $root; storeId = $mainStore; itemCategoryId = $catOptical; nextDueDate = $today.AddDays(-3).ToString('yyyy-MM-dd') } | Out-Null
Invoke-Api POST 'api/maintenance/schedules' @{ inspectionTypeId = $sigCheck; unitId = $root; storeId = $mainStore; itemCategoryId = $catSignal; nextDueDate = $today.AddDays(9).ToString('yyyy-MM-dd') } | Out-Null
Write-Host '  inspections: 2 types, 2 active checklists, 2 schedules (one overdue)'

# ---------------------------------------------------------------- personnel (fictitious)
$people = @{}
# Controlled items: individually serialized (or lot-tracked) and moved only with an authorisation reference.
$insas = Add-Item $catRifles 'WP-RFL-01' 'Rifle, INSAS (Demo record)' 'राइफ़ल INSAS (डेमो)' 'SERIALIZED' $false $false $true
$pistol = Add-Item $catShort 'WP-PST-01' 'Pistol (Demo record)' 'पिस्तौल (डेमो)' 'SERIALIZED' $false $false $true
$grenade = Add-Item $catGrenade 'CS-GRN-01' 'Grenade (Demo record)' 'ग्रेनेड (डेमो)' 'QUANTITY' $true $true $true
$n = 1
foreach ($p in @(
        @('Arjun Mehta (Demo)', 'NK', $aCoy), @('Ravi Kumar (Demo)', 'SEP', $aCoy), @('Sanjay Patil (Demo)', 'LNK', $aCoy), @('Imran Shaikh (Demo)', 'HAV', $aCoy),
        @('Vikram Rathore (Demo)', 'SEP', $bCoy), @('Deepak Negi (Demo)', 'NK', $bCoy), @('Harpreet Gill (Demo)', 'NB_SUB', $root), @('Anil Verma (Demo)', 'CAPT', $root))) {
    $number = 'DEMO-{0:D4}' -f $n; $n++
    $id = (Invoke-Api POST 'api/personnel' @{ personnelNumber = $number; fullName = $p[0]; rankValueId = $ranks[$p[1]] }).id
    Invoke-Api POST 'api/personnel/postings' @{ personId = $id; unitId = $p[2]; postingTypeCode = 'POSTED'; fromDate = $today.AddDays(-50).ToString('yyyy-MM-dd') } | Out-Null
    $people[$p[0]] = $id
}
# Brigade > Battalion > Company > Platoon > Soldier: place A Company's soldiers in its platoons.
Connect-As 'admin' 'Demo-Admin-2026' | Out-Null
$n = 0; foreach ($name in 'Arjun Mehta (Demo)', 'Ravi Kumar (Demo)', 'Sanjay Patil (Demo)') { Invoke-Api POST "api/soldiers/$($people[$name])/transfer" @{ unitId = $aPlatoons[$n % 3] } | Out-Null; $n++ }
Write-Host '  personnel: 8 fictitious people, 3 placed in A Company platoons'
$teamId = (Invoke-Api POST 'api/personnel/teams' @{ unitId = $aCoy; teamCode = 'SIG-DET'; name = 'Signals detachment (Demo)'; leaderPersonId = $people['Imran Shaikh (Demo)'] }).id
foreach ($member in 'Ravi Kumar (Demo)', 'Sanjay Patil (Demo)') { Invoke-Api POST "api/personnel/teams/$teamId/members" @{ personId = $people[$member]; fromDate = $today.AddDays(-40).ToString('yyyy-MM-dd') } | Out-Null }

# ---------------------------------------------------------------- roles and accounts
$storekeeper = (Invoke-Api POST 'api/roles' @{ roleCode = 'STOREKEEPER'; name = 'Storekeeper'; description = 'Receives, issues and returns stock (demo role)' }).id
foreach ($perm in 'trx.document.create', 'trx.document.post', 'inv.stock.view', 'asg.manage', 'per.manage', 'mnt.record', 'rec.record', 'rpt.generate') {
    Invoke-Api POST "api/roles/$storekeeper/permissions" @{ permissionCode = $perm } | Out-Null
}
$quartermaster = (Invoke-Api POST 'api/roles' @{ roleCode = 'DEMO_QM_GENERAL'; name = 'Quartermaster (general role)'; description = 'Checks and approves; oversight and reports (demo role, no portal)' }).id
foreach ($perm in 'apr.decide', 'inv.stock.view', 'per.manage', 'mnt.record', 'rec.record', 'rpt.generate', 'trx.period.manage') {
    Invoke-Api POST "api/roles/$quartermaster/permissions" @{ permissionCode = $perm } | Out-Null
}
$oversight = (Invoke-Api POST 'api/roles' @{ roleCode = 'COMMANDING_OFFICER'; name = 'Commanding Officer'; description = 'Oversight, approvals and reports (demo role)' }).id
foreach ($perm in 'apr.decide', 'inv.stock.view', 'per.manage', 'mnt.record', 'rpt.generate', 'aud.view') {
    Invoke-Api POST "api/roles/$oversight/permissions" @{ permissionCode = $perm } | Out-Null
}
$from = $today.AddDays(-60).ToString('yyyy-MM-dd')
$clerk = (Invoke-Api POST 'api/users' @{ username = 'store.clerk'; displayName = 'Store Clerk (Demo)'; initialPassword = 'Temp-Clerk-2026'; personId = $people['Imran Shaikh (Demo)'] }).id
$qmUser = (Invoke-Api POST 'api/users' @{ username = 'qm.officer'; displayName = 'Quartermaster (Demo)'; initialPassword = 'Temp-QM-2026'; personId = $people['Harpreet Gill (Demo)'] }).id
$coUser = (Invoke-Api POST 'api/users' @{ username = 'co.viewer'; displayName = 'Commanding Officer (Demo)'; initialPassword = 'Temp-View-2026'; personId = $people['Anil Verma (Demo)'] }).id
Invoke-Api POST 'api/role-grants' @{ userId = $clerk; roleId = $storekeeper; scopeUnitId = $root; includeSubunits = $true; validFrom = $from } | Out-Null
Invoke-Api POST 'api/role-grants' @{ userId = $qmUser; roleId = $quartermaster; scopeUnitId = $root; includeSubunits = $true; validFrom = $from } | Out-Null
Invoke-Api POST 'api/role-grants' @{ userId = $coUser; roleId = $oversight; scopeUnitId = $root; includeSubunits = $true; validFrom = $from } | Out-Null
# The seeded approval rules (PD-02) name the APPROVER role as the checker for every approvable action.
$approverRole = ((Invoke-Api GET 'api/roles?take=100').items | Where-Object roleCode -eq 'APPROVER').id
Invoke-Api POST 'api/role-grants' @{ userId = $qmUser; roleId = $approverRole; scopeUnitId = $root; includeSubunits = $true; validFrom = $from } | Out-Null
Invoke-Api POST 'api/role-grants' @{ userId = $coUser; roleId = $approverRole; scopeUnitId = $root; includeSubunits = $true; validFrom = $from } | Out-Null
Write-Host '  roles and accounts: store.clerk, qm.officer, co.viewer'

# ---------------------------------------------------------------- stock movements (maker = store.clerk, checker = qm.officer)
$script:Isv = 100
# Kote SOP: receipts, issues and returns are acknowledged by the receiving party before they are sent
# (a receipt by its receiving authority; an issue or return by the soldier the API resolves from the issue).
function Submit-Doc($id) {
    $doc = Invoke-Api GET "api/documents/$id"
    $kind = if ($doc.document) { $doc.document.documentKindCode } else { $doc.documentKindCode }
    if ($kind -eq 'RECEIPT') { Invoke-Api POST "api/documents/$id/acknowledge" @{ personId = $people['Harpreet Gill (Demo)'] } | Out-Null }
    elseif ($kind -in 'ISSUE', 'RETURN') { Invoke-Api POST "api/documents/$id/acknowledge" @{ personId = $null } | Out-Null }
    Invoke-Api POST "api/documents/$id/submit"
}
function Approve-Pending([string] $Username, [string] $Password, [string] $Remarks, [string] $NewPassword = $null) {
    Connect-As $Username $Password $NewPassword | Out-Null
    $pending = Invoke-Api GET "api/approvals?unitId=$root&status=PENDING&take=200"
    foreach ($request in @($pending.items)) { Invoke-Api POST "api/approvals/$($request.id)/decision" @{ approve = $true; remarks = $Remarks } | Out-Null }
    return @($pending.items).Count
}

Connect-As 'store.clerk' 'Temp-Clerk-2026' 'Demo-Clerk-2026' | Out-Null
$radioSerials = 1..6 | ForEach-Object { (Invoke-Api POST 'api/catalogue/serialized-items' @{ itemTypeId = $radio; serialNumber = ('RS-24-{0:D4}' -f (100 + $_)); receivingUnitId = $root }).id }
$binoSerials = 1..8 | ForEach-Object { (Invoke-Api POST 'api/catalogue/serialized-items' @{ itemTypeId = $binocular; serialNumber = ('BN-7X50-{0:D3}' -f (500 + $_)); receivingUnitId = $root }).id }
$lot = (Invoke-Api POST 'api/catalogue/lots' @{ itemTypeId = $battery; lotNumber = 'LOT-AA-2611'; expiryDate = $today.AddYears(2).ToString('yyyy-MM-dd'); receivingUnitId = $root }).id
$lines = @(
    @{ itemTypeId = $helmet; quantity = 120 }, @{ itemTypeId = $bottle; quantity = 150 }, @{ itemTypeId = $jacket; quantity = 80 },
    @{ itemTypeId = $torch; quantity = 60 }, @{ itemTypeId = $battery; quantity = 400; lotId = $lot }
) + ($radioSerials | ForEach-Object { @{ itemTypeId = $radio; quantity = 1; serializedItemId = $_ } }) + ($binoSerials | ForEach-Object { @{ itemTypeId = $binocular; quantity = 1; serializedItemId = $_ } })
$receipt1 = Invoke-Api POST 'api/documents' @{ documentKindCode = 'RECEIPT'; unitId = $root; effectiveAt = (When 150); lines = $lines; toStoreId = $mainStore; ownerUnitId = $root
    sourceReference = 'CRV/DEMO/0417'; authorityReference = 'Demo supply order 12/2026'; remarks = 'Initial demonstration stock' }
Submit-Doc $receipt1.documentId | Out-Null
$receipt2 = Invoke-Api POST 'api/documents' @{ documentKindCode = 'RECEIPT'; unitId = $aCoy; effectiveAt = (When 130); toStoreId = $aStore; ownerUnitId = $aCoy
    lines = @(@{ itemTypeId = $helmet; quantity = 40 }, @{ itemTypeId = $bottle; quantity = 40 }); sourceReference = 'CRV/DEMO/0421'; authorityReference = 'Demo supply order 13/2026' }
Submit-Doc $receipt2.documentId | Out-Null
Write-Host "  receipts: $($receipt1.documentNumber), $($receipt2.documentNumber) submitted"

$approved = Approve-Pending 'qm.officer' 'Temp-QM-2026' 'Checked against the voucher' 'Demo-QM-2026'
Connect-As 'qm.officer' 'Demo-QM-2026' | Out-Null
Write-Host "  approvals: $approved approved by qm.officer"

Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
function Issue-To($person, $lines, $hoursAgo, $endDays) {
    $created = Invoke-Api POST 'api/assignments' @{ unitId = $root; fromStoreId = $mainStore; personId = $person; effectiveAt = (When $hoursAgo)
        startDate = $today.AddDays(-[math]::Floor($hoursAgo / 24)).ToString('yyyy-MM-dd'); expectedEndDate = $today.AddDays($endDays).ToString('yyyy-MM-dd'); lines = $lines
        authorizationReference = 'Demo order 5/2026'; sourceReference = ('ISV/DEMO/{0:D3}' -f $script:Isv++) }
    Submit-Doc $created.issueDocumentId | Out-Null
    return $created
}
$asg1 = Issue-To $people['Arjun Mehta (Demo)'] @(@{ itemTypeId = $binocular; quantity = 1; serializedItemId = $binoSerials[0] }, @{ itemTypeId = $helmet; quantity = 1 }, @{ itemTypeId = $bottle; quantity = 1 }) 120 30
$asg2 = Issue-To $people['Ravi Kumar (Demo)'] @(@{ itemTypeId = $radio; quantity = 1; serializedItemId = $radioSerials[0] }, @{ itemTypeId = $helmet; quantity = 1 }) 140 -2
$asg3 = Issue-To $people['Sanjay Patil (Demo)'] @(@{ itemTypeId = $binocular; quantity = 1; serializedItemId = $binoSerials[1] }, @{ itemTypeId = $jacket; quantity = 1 }) 100 14
$asg4 = Issue-To $people['Vikram Rathore (Demo)'] @(@{ itemTypeId = $radio; quantity = 1; serializedItemId = $radioSerials[1] }, @{ itemTypeId = $torch; quantity = 2 }) 90 21
$approved = Approve-Pending 'qm.officer' 'Demo-QM-2026' 'Entitlement verified'
Write-Host "  issues: 4 assignments, $approved approved"

# A partial return (one helmet back from Ravi Kumar), approved
Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
$issue2 = Invoke-Api GET "api/documents/$($asg2.issueDocumentId)"
$helmetLine = $issue2.lines | Where-Object itemTypeId -eq $helmet
$serviceable = ((Invoke-Api GET 'api/lookups') | Where-Object listCode -eq 'RETURN_CONDITION').values | Where-Object valueCode -eq 'SERVICEABLE' | Select-Object -ExpandProperty id
$ret = Invoke-Api POST "api/assignments/$($asg2.assignmentId)/returns" @{ effectiveAt = (When 20); lines = @(@{ issueLineId = $helmetLine.id; quantity = 1; returnConditionValueId = $serviceable }) }
Submit-Doc $ret.documentId | Out-Null
Approve-Pending 'qm.officer' 'Demo-QM-2026' 'Received back in good condition' | Out-Null

# Controlled items: received and issued with an authorisation reference, each approved by a second person.
Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
$rifles = 1..4 | ForEach-Object { (Invoke-Api POST 'api/catalogue/serialized-items' @{ itemTypeId = $insas; serialNumber = ('DEMO-RFL-{0:D4}' -f $_); receivingUnitId = $root }).id }
$pistols = 1..2 | ForEach-Object { (Invoke-Api POST 'api/catalogue/serialized-items' @{ itemTypeId = $pistol; serialNumber = ('DEMO-PST-{0:D4}' -f $_); receivingUnitId = $root }).id }
$grenadeLot = (Invoke-Api POST 'api/catalogue/lots' @{ itemTypeId = $grenade; lotNumber = 'DEMO-LOT-G1'; receivingUnitId = $root }).id
$armsLines = @($rifles | ForEach-Object { @{ itemTypeId = $insas; quantity = 1; serializedItemId = $_ } }) + @($pistols | ForEach-Object { @{ itemTypeId = $pistol; quantity = 1; serializedItemId = $_ } }) + @(@{ itemTypeId = $grenade; quantity = 20; lotId = $grenadeLot })
$arms = Invoke-Api POST 'api/documents' @{ documentKindCode = 'RECEIPT'; unitId = $root; effectiveAt = (When 5); lines = $armsLines; toStoreId = $mainStore; ownerUnitId = $root; authorityReference = 'DEMO/AUTH/ARMS/1'; sourceReference = 'CRV/DEMO/0440' }
Submit-Doc $arms.documentId | Out-Null
Approve-Pending 'qm.officer' 'Demo-QM-2026' 'Controlled receipt checked (Demo)' | Out-Null
Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
$armsIssue = Invoke-Api POST 'api/assignments' @{ unitId = $root; fromStoreId = $mainStore; personId = $people['Arjun Mehta (Demo)']; effectiveAt = (When 4); startDate = $today.ToString('yyyy-MM-dd')
    authorizationReference = 'DEMO/AUTH/ISSUE/1'; sourceReference = 'ISV/DEMO/ARMS/1'; lines = @(@{ itemTypeId = $insas; quantity = 1; serializedItemId = $rifles[0] }) }
Submit-Doc $armsIssue.issueDocumentId | Out-Null
Approve-Pending 'qm.officer' 'Demo-QM-2026' 'Controlled issue authorised (Demo)' | Out-Null
Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
Write-Host '  controlled demo records: 4 rifles, 2 pistols, 20 grenades; 1 rifle issued'

# Work left waiting so the approval and oversight screens have real content
Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
$pendingIssue = Issue-To $people['Deepak Negi (Demo)'] @(@{ itemTypeId = $binocular; quantity = 1; serializedItemId = $binoSerials[2] }, @{ itemTypeId = $bottle; quantity = 2 }) 3 10
$pendingReceipt = Invoke-Api POST 'api/documents' @{ documentKindCode = 'RECEIPT'; unitId = $root; effectiveAt = (When 2); toStoreId = $mainStore; ownerUnitId = $root
    lines = @(@{ itemTypeId = $torch; quantity = 25 }, @{ itemTypeId = $battery; quantity = 200; lotId = $lot }); sourceReference = 'CRV/DEMO/0433'; authorityReference = 'Demo supply order 14/2026' }
Submit-Doc $pendingReceipt.documentId | Out-Null
$draft = Invoke-Api POST 'api/documents' @{ documentKindCode = 'RECEIPT'; unitId = $root; effectiveAt = (When 1); toStoreId = $mainStore; ownerUnitId = $root
    lines = @(@{ itemTypeId = $jacket; quantity = 20 }); sourceReference = 'CRV/DEMO/0434'; authorityReference = 'Demo supply order 15/2026'; remarks = 'Awaiting the voucher copy' }
Write-Host "  waiting: $($pendingIssue.documentNumber), $($pendingReceipt.documentNumber) for approval; $($draft.documentNumber) draft"

# ---------------------------------------------------------------- maintenance
# Defects are scoped by the unit that owns the item; repair cases still need installation-wide maintenance rights.
$defect1 = (Invoke-Api POST 'api/maintenance/defects' @{ serializedItemId = $binoSerials[3]; description = 'Left eyepiece fogged; image not clear at distance.'; detectedAt = (When 26); sourceCode = 'OTHER'; reportedByPersonId = $people['Imran Shaikh (Demo)'] }).id
Invoke-Api POST 'api/maintenance/defects' @{ serializedItemId = $radioSerials[2]; description = 'Battery contacts corroded; set does not power on.'; detectedAt = (When 12); sourceCode = 'OTHER' } | Out-Null
$case = (Invoke-Api POST 'api/maintenance/cases' @{ serializedItemId = $binoSerials[3]; defectIds = @($defect1) }).id
Invoke-Api POST "api/maintenance/cases/$case/entries" @{ entryAt = (When 10); entryText = 'Eyepiece removed and cleaned; seal to be replaced.' } | Out-Null
Write-Host '  maintenance: 2 defects, 1 repair case'

# ---------------------------------------------------------------- stock check with a difference
Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
$verification = (Invoke-Api POST 'api/reconciliation/verifications' @{ unitId = $root; storeId = $mainStore; startedAt = (When 6); sourceReference = 'Board of officers DEMO/3'; remarks = 'Monthly check' }).id
Invoke-Api POST "api/reconciliation/verifications/$verification/counts" @{ itemTypeId = $torch; countedQuantity = 56; remarks = 'Counted twice' } | Out-Null
Invoke-Api POST "api/reconciliation/verifications/$verification/counts" @{ itemTypeId = $helmet; countedQuantity = 118 } | Out-Null
$found = Invoke-Api POST "api/reconciliation/verifications/$verification/complete"
Write-Host "  stock check: completed, $(@($found).Count) difference(s) recorded"

# ---------------------------------------------------------------- portals, profiles and a demand in its chain
# Provisional portal profiles are seeded by the installation (pending unit confirmation); the demo only
# grants them to fictitious accounts. Every account holds its own profiles; nobody can select another's.
Connect-As 'admin' 'Demo-Admin-2026' | Out-Null
$roleIds = @{}; foreach ($r in (Invoke-Api GET 'api/roles?take=200').items) { $roleIds[$r.roleCode] = $r.id }
$profiles = @(
    @('bde.auth', 'Brigade Authorising Officer (Demo)', 'BDE_AUTHORITY', $brigade),
    @('bn.co', 'Commanding Officer (Demo)', 'BN_CO', $root),
    @('bn.2ic', 'Second-in-Command (Demo)', 'BN_2IC', $root),
    @('bn.adjt', 'Adjutant (Demo)', 'BN_ADJUTANT', $root),
    @('bn.sm', 'Subedar Major (Demo)', 'BN_SUB_MAJOR', $root),
    @('armourer', 'Armourer (Demo)', 'ARMOURER', $root),
    @('coy.cdr', 'Company Commander A Coy (Demo)', 'COY_COMMANDER', $aCoy),
    @('coy.nco', 'Company NCO A Coy (Demo)', 'COY_NCO', $aCoy),
    @('coy.jco', 'Company JCO A Coy (Demo)', 'COY_JCO', $aCoy),
    @('kote.co', 'Battalion CO, Kote (Demo)', 'KOTE_CO', $root),
    @('kote.nco', 'Battalion NCO, Kote (Demo)', 'KOTE_NCO', $root))
foreach ($p in $profiles) {
    $id = (Invoke-Api POST 'api/users' @{ username = $p[0]; displayName = $p[1]; initialPassword = 'Temp-Portal-2026' }).id
    Invoke-Api POST 'api/role-grants' @{ userId = $id; roleId = $roleIds[$p[2]]; scopeUnitId = $p[3]; includeSubunits = $true; validFrom = $from } | Out-Null
}
# The QM officer also holds the Quartermaster and Kote JCO appointments.
Invoke-Api POST 'api/role-grants' @{ userId = $qmUser; roleId = $roleIds['QUARTERMASTER']; scopeUnitId = $root; includeSubunits = $true; validFrom = $from } | Out-Null
Invoke-Api POST 'api/role-grants' @{ userId = $qmUser; roleId = $roleIds['KOTE_JCO']; scopeUnitId = $root; includeSubunits = $true; validFrom = $from } | Out-Null
foreach ($p in $profiles) { Connect-As $p[0] 'Temp-Portal-2026' 'Demo-Portal-2026' | Out-Null }
Connect-As 'coy.nco' 'Demo-Portal-2026' | Out-Null
$demand = Invoke-Api POST 'api/demands' @{ unitId = $aCoy; purpose = 'Replacement of worn helmets and jackets (Demo)'; requiredBy = $today.AddDays(14).ToString('yyyy-MM-dd')
    lines = @(@{ itemTypeId = $helmet; quantity = 12 }, @{ itemTypeId = $jacket; quantity = 6 }) }
$sent = Invoke-Api POST "api/demands/$($demand.demandId)/submit"
# A soldier registered by the Company NCO, waiting for verification (pending unit confirmation of the chain).
Invoke-Api POST 'api/soldiers' @{ unitId = $aPlatoons[0]; personnelNumber = 'DEMO-0101'; fullName = 'Karan Singh Rathore-Chaudhary (Demo, awaiting verification)' } | Out-Null
Connect-As 'coy.cdr' 'Demo-Portal-2026' | Out-Null
Invoke-Api POST "api/approvals/$($sent.approvalRequestId)/decision" @{ approve = $true; decision = 'APPROVED'; remarks = 'Requirement confirmed (Demo)' } | Out-Null
Connect-As 'coy.nco' 'Demo-Portal-2026' | Out-Null
$draftDemand = Invoke-Api POST 'api/demands' @{ unitId = $aCoy; purpose = 'Torch batteries for night duty (Demo)'; lines = @(@{ itemTypeId = $torch; quantity = 10 }) }
Write-Host "  portals: $($profiles.Count) profile accounts (password Demo-Portal-2026); demand $($demand.demandNumber) waiting for QM verification, $($draftDemand.demandNumber) draft"

# A dispatch in transit from the battalion store to A Coy (received by the Company NCO).
Connect-As 'store.clerk' 'Demo-Clerk-2026' | Out-Null
$dispatch = Invoke-Api POST 'api/documents' @{ documentKindCode = 'TRANSFER'; unitId = $root; effectiveAt = (When 2); fromStoreId = $mainStore; toStoreId = $aStore
    presenceCode = 'IN_TRANSIT'; authorityReference = 'DEMO/DISPATCH/1'; sourceReference = 'DISP/DEMO/1'; lines = @(@{ itemTypeId = $helmet; quantity = 5 }) }
$dispatchSent = Submit-Doc $dispatch.documentId
if ($dispatchSent.approvalRequestId) {
    # The seeded rules send transfers to the APPROVER role; the QM officer decides it under the general role (no profile selected).
    Connect-As 'qm.officer' 'Demo-QM-2026' | Out-Null
    Invoke-Api POST "api/approvals/$($dispatchSent.approvalRequestId)/decision" @{ approve = $true; remarks = 'Dispatch authorised (Demo)' } | Out-Null
}
Write-Host "  dispatch: $($dispatch.documentNumber) in transit to Alpha Company Store"

# Onward distribution inside the battalion (PROVISIONAL, pending unit confirmation): transfers are verified by the
# Kote JCO and authorised by the Kote CO; receipts into A Coy are checked by the Company JCO. Technical acceptance
# stays a separate gate (Armourer inspection). Administrators change or end these rules on the Approval rules screen.
Connect-As 'admin' 'Demo-Admin-2026' | Out-Null
$ruleFrom = $today.ToString('yyyy-MM-dd')
Invoke-Api POST 'api/approvals/rules' @{ actionCode = 'TRX.TRANSFER'; scopeUnitId = $root; includeSubunits = $true; requiresApproval = $true; effectiveFrom = $ruleFrom
    remarks = 'Onward distribution - provisional, pending unit confirmation'
    steps = @(@{ requiredRoleId = $roleIds['KOTE_JCO']; stepActionCode = 'VERIFY' }, @{ requiredRoleId = $roleIds['KOTE_CO']; stepActionCode = 'AUTHORISE' }) } | Out-Null
Invoke-Api POST 'api/approvals/rules' @{ actionCode = 'TRX.RECEIPT'; scopeUnitId = $aCoy; includeSubunits = $true; requiresApproval = $true; effectiveFrom = $ruleFrom
    remarks = 'Company-level check of receipts - provisional, pending unit confirmation'
    steps = @(@{ requiredRoleId = $roleIds['COY_JCO']; stepActionCode = 'VERIFY' }) } | Out-Null
Write-Host '  rules: provisional onward-distribution and company receipt-check rules (pending unit confirmation)'

# ---------------------------------------------------------------- a report
Connect-As 'qm.officer' 'Demo-QM-2026' | Out-Null
$report = Invoke-Api POST 'api/reports' @{ reportCode = 'HOLDINGS'; unitId = $root; outputFormat = 'PDF' }
Write-Host "  report: $($report.fileName)"

Connect-As 'co.viewer' 'Temp-View-2026' 'Demo-View-2026' | Out-Null
Write-Host 'Demonstration data loaded. Accounts: admin / store.clerk / qm.officer / co.viewer (see script header).' -ForegroundColor Green
