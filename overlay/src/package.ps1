# Makes FloorPrices.zip for friends: the program, the instructions and the current price list.
param([string]$Prices = "$PSScriptRoot\..\prices.json")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Compress-Archive -Force -DestinationPath "$root\FloorPrices.zip" -Path "$root\FloorPrices.exe", "$root\README.txt", $Prices
"$([int]((Get-Item "$root\FloorPrices.zip").Length / 1KB)) KB"
