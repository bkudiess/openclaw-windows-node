# Store-update recovery panel: mounted UI proof for #2437

Source: openclaw/openclaw-windows-node PR #2437, head `7924bd4174401ed912d8df3319b38f5674f0b9ad` (clean tree; the run's source identity recorded an empty `git status`).

## What this proves, and what it does not

- The real `ConnectionPage` (production XAML, production resources) is mounted in an isolated WinUI test window and driven through its recovery states. The recovery manager is a fake that returns scripted package results.
- It is not a packaged Store-update E2E, not a real Gateway, not the full tray app, and not an accessibility scan or native keyboard proof.
- Build: **Debug** win-x64 `OpenClaw.Tray.UITests` with the harness overlay (`harness/RecoveryUiProof.targets`) on Windows x64 at 144 DPI (150%).

## Results

| Run | Command | Result |
|---|---|---|
| Light | `scripts/Invoke-RecoveryProof.ps1 -Theme Light` | TRX: total 7, executed 7, passed 7, failed 0, not executed 0 |
| Dark | `scripts/Invoke-RecoveryProof.ps1 -Theme Dark` | TRX: total 7, executed 7, passed 7, failed 0, not executed 0 |
| Light, attempt 1 (superseded) | same | 6 passed, 1 failed (harness bug, below) |

Attempt 1 failed in `CoverageBlockAndEachMissingCompletionReceiptStayUnconfirmed`: the harness asserted that **Check recovery** stays disabled after a terminal `completed` receipt. The product deliberately releases the tracked operation on terminal outcomes (`ConnectionPagePlan.ProjectNativeGatewayRecoveryResult`, pinned by `GatewayRecoveryResult_ReleasesTheTrackedOperationOnlyWhenTerminal`), so Start is enabled again and the next **Check status** is passive. The harness was corrected to assert that contract; no product code changed. The failed run and its freeze are kept locally.

## Identity

| Item | SHA256 |
|---|---|
| Freeze `manifest.json` (head, 2745 source files) | `64386915BB46F23DBDCAF7A9C11B2219410D42F3428121913727DF91232F4860` |
| Freeze `full-source-manifest.json` | `CAC7119C255067EE0A360E3B2DCBCB76D14F2CC595643C6B96618190D098B5DE` |
| Freeze `build-manifest.json` | `F695C179F3A1420376232AFC81DF50CA2B765EBB1F1E7D71406CD1D13EAC03C3` |
| Run source identity (same file for Light and Dark) | `37622EEE96BBAAEC0FA384E86E81A083B8F316AB3E1D779F58EA9EA5DF71C741` |
| Mounted `ConnectionPage.xbf` | `6DBBBE22C08D8BEE3596B641EE34139F87F6CD53B5393E668C66EDF116DF9D81` |
| `Recovery-Light.trx` | `579292543621CB8D6513E923D241925E627ED5C6D4E36E6B2B4F8394423015FB` |
| `Recovery-Dark.trx` | `69A24504F2AE76F5F533CC2354A09C77B6666202B3AFA9E9B2C8E03CB62FBB8D` |
| Executed runner (local path hardcoded; published copy takes `-Repo`) | `4B701B36D66849C2B63C8FAAC9757C4EEE70EB08819117D64808CD81537AF82D` |

Build manifest DLLs:

| DLL | SHA256 |
|---|---|
| `OpenClaw.Tray.UITests.dll` | `73C64B96F7EF9350A0278B651FE42363374FADDB3F25A03EB6E0BDCBEC60B1D5` |
| `OpenClaw.SetupEngine.UI.dll` | `157AC0CE1B9A4DA3C87F2AA14E9A93339D218D5B7BD7301511EB1095C8E152F7` |
| `OpenClaw.SetupEngine.dll` | `8EB9F7652FFFE00899476C177CC3F8444DF456387390B2FD916D0B2AF53C9F17` |
| `OpenClaw.TestSupport.dll` | `AA4E3CA0843D34310146043077BDB503047ACA6A98EAAB80DE49B4B3573436B1` |

## Profile isolation

Each run set `OPENCLAW_TRAY_DATA_DIR`, `OPENCLAW_TRAY_APPDATA_DIR` and `OPENCLAW_TRAY_LOCALAPPDATA_DIR` to its own run directory and stripped inherited `OPENCLAW_*` variables. Safe metadata (path, size, timestamps) of the real `%APPDATA%\OpenClawTray` and `%LOCALAPPDATA%\OpenClawTray` was compared before and after: 246 files each time, one changed. That file is the real tray log, which kept growing after both runs had ended, written by the developer's own tray process that was started before the runs. Each test run wrote its own isolated log. Log contents were not read. The strict "unchanged" check is therefore not met; the one change is attributed to that pre-existing process.

## Files

| File | SHA256 |
|---|---|
| `harness/ConnectionPageRecoveryMountedProofTests.cs` | `B067A90B767DDEC348F1D03FCAAE5A8DC72B15FEB1F395E43A27C98F9A256D79` |
| `harness/RecoveryUiProof.targets` | `84C0C1EFDD586A1348715BBCA65CC2BC36AE3789E945BEC005117248EC1213AB` |
| `screenshots/dark/Recovery-Cancelled-Dark.png` | `53E55206665CECFE820B6F862A048E9C83CEFF6925A1BDA3D15ED10D93F91508` |
| `screenshots/dark/Recovery-CompletedWithoutAdmission-Dark.png` | `27C3DD530FDD6DD88DB297AFBDA9DC31CAC187FD57FF454647D579EFB7EE453C` |
| `screenshots/dark/Recovery-CompletedWithoutBackup-Dark.png` | `27C3DD530FDD6DD88DB297AFBDA9DC31CAC187FD57FF454647D579EFB7EE453C` |
| `screenshots/dark/Recovery-CompletedWithoutDoctor-Dark.png` | `27C3DD530FDD6DD88DB297AFBDA9DC31CAC187FD57FF454647D579EFB7EE453C` |
| `screenshots/dark/Recovery-CompletedWithoutStart-Dark.png` | `27C3DD530FDD6DD88DB297AFBDA9DC31CAC187FD57FF454647D579EFB7EE453C` |
| `screenshots/dark/Recovery-Confirmation-Dark.png` | `21DA7149A45300BFF5E06FE40C225B383B36B01D9FB61441F46B3B845B21DF14` |
| `screenshots/dark/Recovery-CoverageUnverified-Dark.png` | `A89D5E2F738A69300EA91E74C62AD278E552EA1B737AC5E177D500E389267CF4` |
| `screenshots/dark/Recovery-EarlierTargetBlocked-Dark.png` | `E67B8140F6CD7F7FC7893601D42DC75A782AAE01EE9D5CE01D586230F7C14B80` |
| `screenshots/dark/Recovery-LostAcknowledgment-Dark.png` | `7A7076CD493F2BC7096958AD7130D0FAE9F2DC9911B25E72BCD4109EA7AF021E` |
| `screenshots/dark/Recovery-NewerData-Dark.png` | `E94304C3D873D2E6D2636900D6B929BC860D8AEB6B6AFC3898A724B6E898AD71` |
| `screenshots/dark/Recovery-NoRecoveryContract-Dark.png` | `95868842788E7CD2274EC19D6F2EB446C49B181B75746BD73DC514AC9E8E8F74` |
| `screenshots/dark/Recovery-NoRepairCapability-Dark.png` | `4826C1FB4CE343B8D0C6FBAC875905F17D0BC3CCD0A077C5AD58C9C957E2980C` |
| `screenshots/dark/Recovery-OlderSchemaGuidance-Dark.png` | `EDD093507BCA4004AA687B976180AC8BDAF2D32347E4B4F865AD09A209F1FA57` |
| `screenshots/dark/Recovery-PassiveIdOnly-Dark.png` | `26678F8EC7E51C0CF29FAEBECC18C41F7D206C0489301AF28EB4380207D18D00` |
| `screenshots/dark/Recovery-UnknownCapabilityVersion-Dark.png` | `57ED69B4E908721239B14A62FA91FE6E04BED85853E83F8FCBB9FFE271433869` |
| `screenshots/dark/Recovery-UnknownData-Dark.png` | `9002123FEF9D612E4C12C70145EA7FB334AC77BA92786C4EBA901627B3C32EE4` |
| `screenshots/dark/Recovery-UnsupportedDoctorProtocol-Dark.png` | `E68C138BB222F81EABDD884483263D813B34B83EF8D79E776F1E32E56623340B` |
| `screenshots/light/Recovery-Cancelled-Light.png` | `3B2D5DEBD6FFA9AE3F0AB821551663178DDCFB744AA00DA0F79E3EE8E6783E26` |
| `screenshots/light/Recovery-CompletedWithoutAdmission-Light.png` | `AB2FAC3355DA820103092B7EDD0DEFBD22B15583BA5D833477E3094DD348B78E` |
| `screenshots/light/Recovery-CompletedWithoutBackup-Light.png` | `AB2FAC3355DA820103092B7EDD0DEFBD22B15583BA5D833477E3094DD348B78E` |
| `screenshots/light/Recovery-CompletedWithoutDoctor-Light.png` | `AB2FAC3355DA820103092B7EDD0DEFBD22B15583BA5D833477E3094DD348B78E` |
| `screenshots/light/Recovery-CompletedWithoutStart-Light.png` | `AB2FAC3355DA820103092B7EDD0DEFBD22B15583BA5D833477E3094DD348B78E` |
| `screenshots/light/Recovery-Confirmation-Light.png` | `B8B83B0FAC43D239873A022650A98435AEE9EBB397E65BA285567630B3B1B07B` |
| `screenshots/light/Recovery-CoverageUnverified-Light.png` | `A914A493C274225E2E339B41FC91F93186039D4339108FF22B14EE1950C844FE` |
| `screenshots/light/Recovery-EarlierTargetBlocked-Light.png` | `B6C6594C70BA341A2A63D93BF5D5B329B50C51ABEE7BEDF2104254822FA19BD2` |
| `screenshots/light/Recovery-LostAcknowledgment-Light.png` | `FB90B7CDBD5E85BCEB49227D46910C18D6DE8D5BE2706DEB2EDB6E26A43977E2` |
| `screenshots/light/Recovery-NewerData-Light.png` | `44EBE5AA3BFA216F982D4FA03B46AFF262C7EF3949A0D46609C6936681823799` |
| `screenshots/light/Recovery-NoRecoveryContract-Light.png` | `DABC3DDC1225250DFB4F6D5160FAC4006D872F976E27836E997AA8EACDD4F61E` |
| `screenshots/light/Recovery-NoRepairCapability-Light.png` | `76D0372FA3BAF0018C96B1C8D37550C53C9F5B472ACA7FC26CB33CDB5A843979` |
| `screenshots/light/Recovery-OlderSchemaGuidance-Light.png` | `8C1CA8126FB300BA3587E13118CD364D1D8F666B2DA91745E42797F05CD5A154` |
| `screenshots/light/Recovery-PassiveIdOnly-Light.png` | `58A3DB537334295DCD587DCA119060AB6153C87F6898E3EEDB3E8A00B1F526DC` |
| `screenshots/light/Recovery-UnknownCapabilityVersion-Light.png` | `0CC831C6F036117EEB34EEC3D087E5E28CDAB79A807CC2A26FBCE2CAD22B70D8` |
| `screenshots/light/Recovery-UnknownData-Light.png` | `0AB4824F95F4E9AB2102B8B1CE6D03CF5ED85172ABAA8247161DCCD21C8D2A70` |
| `screenshots/light/Recovery-UnsupportedDoctorProtocol-Light.png` | `314D9F2A62D15FB9317A0A063260796043A9F961D4049E57FC59A4734F1B810D` |
| `scripts/Invoke-RecoveryProof.ps1` | `6AFC26442E8DD020FA1C452B4ECB2336924F0630D6BD2513CC43C16DF43D4753` |
| `scripts/New-UiProofFreeze.ps1` | `0E8AE1184E95D5F6CF824483F83DEAB86A886130DB808E824FC4E69B96F26749` |
