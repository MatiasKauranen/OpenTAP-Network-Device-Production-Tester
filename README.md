# OpenTAP Network Device Production Tester

A working C# demonstration of production testing a simulated telecommunications device. It uses the real OpenTAP engine, DUT and instrument resources, TestStep plugins, native verdicts, `.TapPlan` serialization, and a ResultListener. All measurements come from a deterministic in-memory model; no equipment, network interface, VISA driver, or device connection is needed.

## Prerequisites and version selection

[OpenTAP](https://doc.opentap.io/Developer%20Guide/What%20is%20OpenTAP/Readme.html) is an extensible test automation engine. A plan sequences test steps, the engine opens their resources, and result listeners receive published measurements. The CLI runs plans; a graphical editor is a separate application.

The official [developer guide](https://doc.opentap.io/Developer%20Guide/Introduction/Readme.html), [NuGet setup guide](https://doc.opentap.io/Developer%20Guide/Getting%20Started%20in%20Visual%20Studio/Readme.html), and [runtime migration guide](https://doc.opentap.io/Developer%20Guide/Migrating%20to%20.NET%209/Readme.html) were consulted before implementation. OpenTAP 9.29 and later uses .NET 9. The selected NuGet package and SDK were verified against NuGet and Microsoft's release metadata, then built and executed together on Windows x64.

| Component | Pinned version |
| --- | --- |
| .NET SDK | 9.0.321 (`global.json`, includes runtime 9.0.23) |
| OpenTAP SDK and CLI | 9.35.0 (the NuGet package supplies both) |
| Target framework / language | net9.0 / C# 13 |
| Microsoft.NET.Test.Sdk | 17.14.1 |
| xUnit | 2.9.3 |
| xUnit Visual Studio adapter | 3.1.1 |

Use Windows x64 and PowerShell 5.1 or later. For Visual Studio 2022, use version 17.14 with .NET development tools. The [Microsoft SDK download page](https://dotnet.microsoft.com/en-us/download/dotnet/9.0) describes SDK installation and Visual Studio compatibility. The SDK pin is deliberate: an installed .NET 7 SDK cannot build this solution. NuGet lock files also pin transitive packages, and validation restores in locked mode.

## Quick start in Windows PowerShell

Run these commands from the repository root. Git and internet access are needed for the initial clone and restore.

```powershell
git clone https://github.com/MatiasKauranen/OpenTAP-Network-Device-Production-Tester.git
Set-Location OpenTAP-Network-Device-Production-Tester

# Download the exact SDK into .tools/dotnet, without changing your system SDK.
./scripts/Setup.ps1 -InstallLocalSdk
./scripts/Validate.ps1
```

If the exact SDK is already installed, use `./scripts/Setup.ps1` without the switch. If you already have this repository, start with the setup command. `Environment.ps1` selects a local SDK when present and keeps the CLI home and NuGet cache inside the repository. Dot-source it before running `dotnet` or `tap.exe` directly in a new terminal:

```powershell
. ./scripts/Environment.ps1
dotnet --version
dotnet restore ProductionTester.sln --locked-mode
dotnet build ProductionTester.sln --configuration Release --no-restore
dotnet test ProductionTester.sln --configuration Release --no-build --no-restore
./scripts/Run-Demos.ps1
./scripts/Package.ps1
```

`Validate.ps1` performs all five checks: restore, build, xUnit tests, all CLI demonstrations, and package creation followed by installation into a fresh OpenTAP directory. It throws on any unexpected outcome. Intentional Fail and Error scenarios must produce their exact expected verdict, exit code, and report count.

The solution can also be opened as `ProductionTester.sln` in Visual Studio. Set its configuration to Release and build. Test Explorer discovers the xUnit tests. Packaging is explicit through `Package.ps1`, so an IDE build does not install plugins or download editor packages.

## Architecture

| Location | Responsibility |
| --- | --- |
| `src/ProductionTester/Simulation` | Device model, deterministic scenarios, inclusive acceptance evaluation |
| `src/ProductionTester/Resources` | `SimulatedNetworkDevice : Dut` and four `Instrument` plugins |
| `src/ProductionTester/Steps` | Eight `TestStep` plugins and shared measurement publishing |
| `src/ProductionTester/Reporting` | `ProductionResultListener : ResultListener`, CSV and JSON serialization |
| `TestPlans` | Nine executable native OpenTAP plans |
| `Settings` | Bench profiles and production result listener configuration |
| `tools/Demo` | Plan/profile generator using OpenTAP's serializer |
| `tests/ProductionTester.Tests` | Unit tests and real-engine integration tests |
| `scripts` | Reproducible PowerShell setup, execution, validation and packaging |
| `.github/workflows/ci.yml` | Windows CI with reports and build artifacts |

The device model contains the simulated behavior; it has no test limits. Instruments manage their connections and expose measurements or supply operations. Steps decide whether measurements meet configurable limits. The listener only handles reporting; it never controls power or test flow. The generator constructs `OpenTap.TestPlan` objects; execution always belongs to OpenTAP.

The DUT exposes its serial number, firmware, power state, voltage, current, temperature, communication status and packet loss. It resets to powered off in `Open()`. `Close()` powers it off even if the plan fails. The supply also powers off any device it powered on when closing. Each production step's `PostPlanRun()` powers off its DUT, which also protects callers that keep a plan open between runs. Cleanup operations are idempotent and do not inject faults.

## Run a plan using the OpenTAP CLI

After the Release build:

```powershell
. ./scripts/Environment.ps1
$tapDirectory = Join-Path $PWD 'src/ProductionTester/bin/Release/net9.0'
Copy-Item -LiteralPath ./Settings -Destination $tapDirectory -Recurse -Force
$tap = Join-Path $tapDirectory 'tap.exe'

& $tap run (Join-Path $PWD 'TestPlans/Healthy.TapPlan') --settings Healthy --non-interactive
$LASTEXITCODE  # 0
```

The NuGet SDK puts the genuine CLI and engine in this build directory, alongside the discoverable plugin DLL. No globally installed `tap` command is required. The CLI changes its working directory to its installation directory. Consequently, the default reports are under **`src/ProductionTester/bin/Release/net9.0/Results`**, even when you launch it from the repository root.

A plan references resources by name. Its simulation scenario and injected instrument fault are in its **matching bench profile**. Always pass the profile shown below. `Settings/Results.xml` configures the listener independently of the selected bench.

| Plan and `--settings` profile | Expected verdict | CLI exit | Published measurements |
| --- | --- | --- | --- |
| Healthy | Pass | 0 | 8 |
| VoltageFailure | Fail | 30 | 8 |
| CurrentFailureCritical | Fail | 30 | 4 |
| FirmwareFailure | Fail | 30 | 8 |
| TemperatureFailure | Fail | 30 | 8 |
| CommunicationFailure | Fail | 30 | 8 |
| MeasurementError | Error | 50 | 3 |
| ConnectionError | Error | 50 | 0 |
| MultipleDevices | Pass | 0 | 24 |

`VoltageFailure` continues through the remaining tests and explicit power-off. `CurrentFailureCritical` uses a native step break condition to stop on the failed current measurement. `MeasurementError` stops at voltage measurement; `ConnectionError` fails while opening the multimeter, before any steps run. Both still produce a run summary. `MultipleDevices` repeats the eight-step production sequence for three separately identified DUT resources (`NET-0001` through `NET-0003`) within one plan run.

```powershell
& $tap run (Join-Path $PWD 'TestPlans/VoltageFailure.TapPlan') --settings VoltageFailure --non-interactive
$LASTEXITCODE  # 30 is expected for this demonstration
./scripts/Run-Demos.ps1  # verifies all nine cases and archives their reports
```

## Test sequence and acceptance limits

| Step | Default acceptance criterion |
| --- | --- |
| DeviceIdentificationStep | Serial number is nonempty |
| PowerOnStep | Supply enabled, using a configurable 5 V setpoint |
| VoltageTestStep | 4.75–5.25 V |
| CurrentTestStep | 100–500 mA |
| FirmwareVersionTestStep | Exact ordinal match to `1.0.0` |
| TemperatureTestStep | 0–70 °C |
| CommunicationTestStep | Link is up and packet loss is at most 1% |
| PowerOffStep | Supply disabled |

Numeric bounds are inclusive. Current values and limits are in **mA**, temperatures in **°C**, and packet loss in percent (1 means 1%). A healthy powered device measures 5 V, 250 mA, 35 °C, and 0.1% packet loss. Scenarios use fixed values, without randomness or timing-dependent drift.

`Display`, `Unit` and validation rules expose settings in the editor. Rules reject missing resources, non-finite or reversed limits, an empty expected firmware, invalid supply voltage, and packet loss limits outside 0–100%. A non-finite instrument result is an Error; a valid measurement outside acceptance limits is a Fail.

Steps use `UpgradeVerdict` and the engine's normal propagation. A later successful step cannot erase an earlier Fail or Error. Plans break on Error; the critical current step additionally breaks on Fail. The [OpenTAP Test Step guide](https://doc.opentap.io/Developer%20Guide/Test%20Step/Readme.html) explains native verdict ordering, publication and break conditions.

## Change limits or simulate failures

In an editor, select a measurement step and change its Limits properties, then save the `.TapPlan`. Resource scenarios are configured in the DUT's Simulation group; instrument errors are configured with the instrument's Injected fault property. Scenario changes take effect when the DUT is opened for the next run. Do not edit resources during execution.

For a CLI-only example, create a separate plan that accepts the voltage-failure scenario's 6 V measurement:

```powershell
New-Item -ItemType Directory -Force ./artifacts | Out-Null
[xml]$planXml = Get-Content ./TestPlans/VoltageFailure.TapPlan -Raw
$voltageStep = $planXml.TestPlan.Steps.TestStep |
    Where-Object { $_.type -eq 'ProductionTester.Steps.VoltageTestStep' }
$voltageStep.UpperLimit = '6.25'
$modifiedPlan = Join-Path $PWD 'artifacts/RelaxedVoltage.TapPlan'
$planXml.Save($modifiedPlan)
& $tap run $modifiedPlan --settings VoltageFailure --non-interactive
$LASTEXITCODE  # 0; the changed plan now accepts 6 V
```

The DUT scenarios are `Healthy`, `VoltageOutsideLimits` (6 V with a 5 V supply), `ExcessiveCurrent` (750 mA), `IncorrectFirmware` (`0.9.0`), `ExcessiveTemperature` (85 °C), and `CommunicationFailure` (link down, 100% loss). All other healthy measurements remain unchanged. Instruments independently support `None`, `ConnectionError`, and `MeasurementError`; infrastructure faults do not masquerade as rejected devices.

The shipped limits are regular serialized step properties. To change one from CLI using `-e`, first right-click the property in a compatible editor and parameterize it on the test plan. Save the plan, inspect its names with `tap run <plan> --list-external-parameters`, then supply `-e "<parameter name>=<value>"`. The shipped plans require no external parameters.

## Install the plugin and use a graphical editor

The CLI demonstrations do not require a GUI. For a GUI, use an [OpenTAP-compatible editor](https://doc.opentap.io/User%20Guide/Editors/Readme.html) whose package dependencies support the pinned OpenTAP engine. Editor installation and any editor license are separate from this project.

Create the TapPackage, then install it into an existing **OpenTAP 9.35.0** editor installation that you control:

```powershell
./scripts/Package.ps1
$editorDirectory = 'C:\OpenTAP'  # replace with your editor installation directory
$package = (Resolve-Path './artifacts/packages/Production.Tester.1.0.0.TapPackage').Path
& "$editorDirectory/tap.exe" package install $package --non-interactive
& "$editorDirectory/tap.exe" package show 'Production Tester' --offline --include-plugins
```

Restart the editor after installing. The plugin types appear under **Production Tester**. Package installation adds the plugin and its README; it does not replace an editor's resource or result settings.

To configure a sequence manually:

1. In the editor's resource/bench settings, add one **Simulated Network Device**. Set its name, serial number and scenario.
2. Add **Simulated Power Supply**, **Simulated Multimeter**, **Simulated Temperature Sensor**, and **Simulated Network Analyzer**. Keep injected faults at None for a healthy run.
3. In result settings, add and enable **Production Results**. Choose a writable output directory.
4. Create a test plan and add the eight steps in the order listed above. Assign the DUT on every step, the supply on power steps, the multimeter on voltage/current steps, and the sensor/analyzer on their respective steps.
5. Configure the acceptance limits and firmware. Set the plan's break conditions to Error. For a critical current check, also select Fail in that step's break conditions.
6. Save and run the plan. Inspect its step verdicts, log, and exported reports.

To use the shipped profiles in that installation, copy their named directories into `<editor installation>/Settings/Bench`, then select the matching profile and open the plan from this repository. Add the result listener through the editor so its existing result settings are preserved. GUI labels vary between editors.

## Inspect results

Each production run gets its own directory named with a UTC timestamp and OpenTAP's run GUID. Reports are written with exclusive file creation, so a previous run cannot be overwritten.

* `results.json`: run ID, UTC timestamp, final verdict, total execution duration, error details and a Results array.
* `results.csv`: one Measurement row per published result, followed by a Summary row containing the final verdict and total duration.
* `engine.log`: the engine's execution log up to report completion, including infrastructure startup errors.

Measurements contain the run ID, step run ID, serial number, UTC timestamp, step name, measured value, unit, applicable limits or expected value, final step verdict, engine-measured duration in seconds and error details. `MeasuredValue` is a string because serials, firmware, booleans and numeric values share one schema. Numeric strings use invariant culture; inapplicable limits are null in JSON and empty in CSV. CSV quotes and embedded newlines are escaped.

```powershell
$reportFile = Get-ChildItem "$tapDirectory/Results" -Filter results.json -Recurse |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
$report = Get-Content -LiteralPath $reportFile.FullName -Raw | ConvertFrom-Json
$report | Select-Object TestRunId, FinalVerdict, TotalExecutionDurationSeconds, ErrorDetails
$report.Results | Format-Table SerialNumber, TestStepName, MeasuredValue, Unit, Verdict
Import-Csv (Join-Path $reportFile.DirectoryName 'results.csv') | Format-Table
```

The listener collects tables and step callbacks and reconciles final durations/verdicts in `OnTestPlanRunCompleted`. It supports results arriving after step-completion callbacks. It publishes the CSV and JSON as native OpenTAP artifacts. An unwritable destination fails during resource opening; a later export failure upgrades the run to Error. Details on listener callbacks are in the [ResultListener API reference](https://doc.opentap.io/api/class_open_tap_1_1_result_listener.html).

`Run-Demos.ps1` archives each verified report and CLI log under `artifacts/demo-results/<invocation GUID>`. xUnit reports from validation are under `artifacts/test-results/<configuration>/<invocation GUID>`. Integration-test production reports are under the test project's build output in `TestResults`.

## Add a test step

Add a C# file under `src/ProductionTester/Steps`. For example, this complete step reuses the device model and native publishing/cleanup through `ProductionStep`:

```csharp
using OpenTap;

namespace ProductionTester.Steps;

[Display("Link Status Test", "Checks the simulated DUT link.", "Production Tester")]
public sealed class LinkStatusTestStep : ProductionStep
{
    public LinkStatusTestStep() { Name = "Link Status Test"; }

    protected override Measurement Measure()
    {
        Device.Model.RequirePowered();
        bool connected = Device.CommunicationStatus;
        return new Measurement(connected.ToString(), "", null, null, "True", connected);
    }
}
```

Rebuild, add an integration test that executes the step after power-on, and insert it into a plan in the editor. For new hardware-backed measurements, add the operation to an instrument first and keep acceptance criteria in the step. Use `Rules.Add` for configurable settings and expose units with `[Unit]`. Returning a failed measurement gives Fail; throwing an instrument/software exception gives Error and publishes its details. Resource references must be assigned in the plan.

## Regenerate plans and package

The plans and profiles are checked in and ready to execute. The generator is optional and intentionally rewrites all demo files with new step IDs:

```powershell
. ./scripts/Environment.ps1
dotnet run --project tools/Demo --configuration Release -- generate .
./scripts/Run-Demos.ps1
./scripts/Package.ps1
```

`package.xml` defines version 1.0.0 and requires OpenTAP 9.35.0. `Package.ps1` invokes `tap package create`, writes `artifacts/packages/Production.Tester.1.0.0.TapPackage`, installs it in an isolated runtime under `artifacts/package-smoke`, and executes the Healthy plan with that installed plugin. This checks discovery without the build-directory plugin DLL. The [official packaging guide](https://doc.opentap.io/Developer%20Guide/Plugin%20Packaging%20and%20Versioning/Readme.html) describes the manifest format.

## Validation and CI

The xUnit suite covers inclusive boundaries, invalid settings, power transitions, every simulation scenario, exact firmware checks, communication checks, instrument faults, JSON round trips, CSV escaping and protection against overwrites. Integration tests load the checked-in plans using `TestPlan.Load`, execute them using `TestPlan.Execute`, verify native verdicts and published results, and assert that resources close and power is off. Regressions cover critical Fail, measurement Error, resource-opening Error, cancellation while powered, a missing power-off step, continued execution after Error, repeated runs, and a caller keeping the plan open.

GitHub Actions runs `Validate.ps1` on Windows, then uploads TRX reports, CSV/JSON/logs, the plugin build and the TapPackage. Expected failure demonstrations are checked explicitly: CI does not ignore a nonzero exit code or use blanket `continue-on-error`.

## Limitations

This is a teaching simulation, not electrical or network test equipment. Fixed values demonstrate plugin development and sequencing; they do not model calibration, packet timing, noise, thermal dynamics or actual firmware transport. Firmware comparison is an exact identifier match, not semantic-version ordering.

The supported setup and package workflow targets Windows x64; Linux/macOS and GUI automation have not been validated. The optional graphical editor is not bundled. Cleanup is verified for normal OpenTAP completion, failures and cooperative cancellation; forcibly terminating a process cannot run managed cleanup callbacks. Startup failures before any step runs have a run summary and engine error details, but no invented device measurement rows.

Result export is synchronous at plan completion. A failed disk write can leave a partial report; inspect the run verdict/log and resolve the destination error. The implementation uses one listener instance per concurrently executing plan. No external result server, database, hardware driver or GUI test runner is included.
