[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$baseUrl = 'http://127.0.0.1:8080'

$health = Invoke-RestMethod -Uri "$baseUrl/health" -TimeoutSec 10
$models = Invoke-RestMethod -Uri "$baseUrl/v1/models" -TimeoutSec 10

[pscustomobject]@{
    Status = $health.status
    Model = $models.data[0].id
    ContextSize = $models.data[0].meta.n_ctx
    Quantization = $models.data[0].meta.ftype
}
