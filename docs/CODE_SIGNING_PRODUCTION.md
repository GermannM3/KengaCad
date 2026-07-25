# Code signing для продаж (Windows)

Self-signed PFX снимает «NotSigned», но **Smart App Control / SmartScreen** всё равно могут блокировать.

## Для коммерческих установок нужен CA-сертификат

1. Купить **OV** (минимум) или **EV** Authenticode у DigiCert / Sectigo / GlobalSign.
2. Получить `.pfx` + пароль.
3. Локально:
   ```powershell
   $env:KENGACAD_CODESIGN_PFX = "C:\secure\kengacad.pfx"
   $env:KENGACAD_CODESIGN_PASS = "***"
   .\installers\Sign-Authenticode.ps1 -Files @(".\installers\Output\KengaCAD_Professional_Setup.exe")
   ```
4. GitHub Actions secrets:
   - `KENGACAD_CODESIGN_PFX_BASE64`
   - `KENGACAD_CODESIGN_PASS`
5. Проверить на чистой Windows 11 с включённым Smart App Control.

До покупки CA — честно писать в README: «при блоке SmartScreen → Подробнее → Выполнить в любом случае» или раздавать ZIP.

Пилот на живом роботе: см. [SHOP_FLOOR.md](SHOP_FLOOR.md).
