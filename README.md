# Eddy3D-BatchRunner

[![Build](https://github.com/Eddy3D-Dev/Eddy3D-BatchRunner/actions/workflows/build.yml/badge.svg)](https://github.com/Eddy3D-Dev/Eddy3D-BatchRunner/actions/workflows/build.yml)

BatchRunner is a lightweight, single-server Windows queue runner for `.bat`-driven simulations: OpenFOAM wind cases and Eddy3D MRT / UTCI variants. It detects core usage from `-np` flags, schedules FIFO execution up to the physical core limit, and persists the queue across restarts.

![BatchRunner UI](assets/screenshot.png)

## Features

- WPF GUI with drag/drop add and drag/drop reordering
- FIFO queue with automatic scheduling based on required cores
- Per-job logging, timing, exit codes, and status tracking
- Auto-retry on failure (one retry when enabled)
- Queue persistence in a local JSON file next to the app

## What counts as a case

Drop a folder (or pick one with *Add folder*). It is queued when it holds any of these scripts, which
run in this order; a `Scripts` sub-folder is used when there is one:

| Workflow | Scripts |
| --- | --- |
| Wind (OpenFOAM) | `run_mesh.bat`, `symbolic_link_creator.bat`, `run_sim_all.bat`, `run_postprocess_U_all.bat`, `save_results_to_dataset.bat`, `delete_processor_folders.bat` |
| MRT / UTCI | `run_mrt.bat`, `run_utci.bat` |

A folder that holds no script itself is read as a **study root**: every sub-folder that is a case is
queued, in natural name order (`variant_2` before `variant_10`). That is how a parametric study runs:
one folder per combination, drop the root, start the queue.

A case that fails does not stop the others. A case that finished leaves `batch_runner_summary.log` in
its folder, and dropping the study root again shows it as completed instead of running it twice.

### MRT variants

Eddy3D's MRT workflow (view factors, surface temperatures with EnergyPlus, mean radiant temperature)
runs outside Grasshopper as one command, `E3D mrt config.json`, over a folder that carries everything
the run needs:

```
study/
  canyon_h12_a0/
    config.json        the MRT config: weather file, surfaces and materials, sensors, settings
    weather.epw
    ground.stl  buildings.stl  ...
    sensors.csv
    run_mrt.bat        E3D.exe mrt config.json --out results
    run_utci.bat       optional: E3D.exe utci --mrt results\mrt.npy --epw weather.epw ...
  canyon_h12_a1/
  ...
```

BatchRunner runs the scripts and reads one thing from `config.json`: `settings.parallelism`.

- `"auto"` or absent: the variant claims every core, so variants run **one after the other**.
- a number: that many cores, so several variants run side by side up to the core limit.
- `"off"`: one core.

A script must exit 0 for its variant to count as completed.

## How core usage is detected

- Each `.bat` file is scanned for `-np` flags (for example: `mpiexec -np 24`).
- The maximum `-np` value found is treated as the job's required cores.
- If no `-np` is found, the job defaults to 1 core.
- Every script of a wind case claims what its `run_mesh.bat` asks for.
- An MRT variant has no `-np`: see "MRT variants" above.

## Files written next to the app

- `batchrunner_state.json`: persisted queue and settings
- `logs/`: per-job log files (one log per run)

## Build and run (developer)

```powershell
dotnet restore
dotnet run --project .\BatchRunner\BatchRunner.csproj
```

## Tests

```powershell
dotnet test .\BatchRunner.Tests
```

The tests cover folder discovery and core detection and run on any OS.

## Publish single EXE

```powershell
dotnet publish .\BatchRunner\BatchRunner.csproj -c Release
```

The single EXE will be in `BatchRunner\bin\Release\net8.0-windows\win-x64\publish`.

## Publish via script

```powershell
.\publish.bat
```

The publish output will be in `publish`.

## Releases

Releases are created automatically via GitHub Actions:

| Branch    | Trigger   | Tag                 | Type        |
| --------- | --------- | ------------------- | ----------- |
| `dev`     | Push      | `{version}-pre.{N}` | Pre-release |
| `release` | Merged PR | `{version}`         | Release     |

Version is read from `BatchRunner.csproj`. Bump the version before merging to `release` to create a new release.
