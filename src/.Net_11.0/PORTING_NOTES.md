# .NET 11 port: notes

This branch moves NX-StarWave from .NET Framework 4.7.2 to **.NET 11 (`net11.0-windows10.0.19041.0`, WPF, win-x64)**.
The source now lives in `src/NX-StarWave/` (it was `src/.Net_Framework_4.7.2/`).

## Build and run (Windows)

1. Install the .NET 11 SDK (or Visual Studio with .NET 11 support).
   To only *run* a prebuilt copy, the .NET 11 Desktop Runtime is enough.
2. Install a VISA implementation with VISA.NET support for .NET (not only .NET Framework).
   Examples are NI-VISA, Keysight IO Libraries and R&S VISA. You don't need one if you only use the AR488 serial adapter.
3. `dotnet build src/NX-StarWave/NX-StarWave.sln`
4. `dotnet run --project src/NX-StarWave/NX-StarWave.csproj`
5. Processing tests (run on any OS): `dotnet run --project src/NX-StarWave.Tests`

## Project changes

- Converted to an SDK-style `.csproj` with `PackageReference`. `packages.config`, binding redirects and `App.config` are gone.
- Removed references the code never used: Entity Framework 6 (only plain `SQLiteConnection` is used), `System.Web`,
  Windows Forms, log4net, Microsoft.Xaml.Behaviors, and the in-box polyfills (`System.Memory`, `System.ValueTuple`, ...).
- Removed the unused `Properties/Settings.*` files.
- Replaced `Ookii.Dialogs.Wpf` with the built-in WPF `Microsoft.Win32.OpenFolderDialog`.
- Removed the ROBOCOPY post-build step that moved DLLs into `NX_StarWave_Files\`. Modern .NET resolves
  dependencies from `*.deps.json` and does not support `<probing privatePath>`, so the moved DLLs would not load.
  For a tidy single-folder release, use `dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true`.
- VISA: the old build loaded `Ivi.Visa` 5.11 from the GAC, which modern .NET cannot use.
  It now references the IVI Foundation `IviFoundation.Visa` 8.0.0 package. The API (`GlobalResourceManager`,
  `MessageBasedFormattedIO`) is unchanged.
- The target framework includes a Windows 10 SDK version (`10.0.19041.0`) so ReactiveUI.WPF uses its modern .NET build
  instead of falling back to the .NET Framework one. `SupportedOSPlatformVersion` stays 7.0, so this doesn't raise the minimum Windows version.
- log4net (pulled in by NodeNetwork) is pinned to 3.6.0 to fix advisory GHSA-4f7c-pmjv-c25w. NodeNetwork's only log4net call,
  `LogManager.GetLogger`, is checked to exist in 3.6.0.

## Bug fixes and improvements

| Area | Problem | Fix |
|---|---|---|
| Locale | `double.Parse` used the PC's locale. On French (Canada), German, etc. every WFMPre parse threw `FormatException` (confirmed) | Instrument parsing uses `InvariantCulture`; the app also sets invariant culture at startup for the other ~90 parses |
| Time axis | `Linspace(start, start + N·XINCR, N)` spaced points by `N/(N−1)·XINCR` (0.2% error at 500 points, confirmed) | `x[i] = start + i·XINCR` |
| Parser | `BN_FMT`/`BYT_OR` were read but ignored; a short CURVE read threw an index error | Supports RP/RI (signed) and MSB/LSB in 8 and 16 bit; reports truncated data clearly; no `RemoveRange` buffer copy |
| FFT DC bin | DC was scaled by `2/N` and `/√2`, reading √2 (+3 dB) high | Shared `Spectrum_Scaling.Bin_Rms`, now used by all 6 FFT windows (17 copies of the formula replaced) |
| FFT silence | `Log10(0)` gave `-∞` and broke axes and peak finding | Clamped to a −400 dB floor |
| FFT averaging | Averaged dB values, which reads noise about 2.5 dB low (confirmed in tests) | Averages linear power, then converts back, in all 4 averaging FFT windows |
| Window dragging | MahApps 2.4.9 reflected on `Window.CriticalHandle`, removed in .NET 10+, so no MetroWindow could be dragged | MahApps.Metro 2.4.11 / ControlzEx 5.0.2 (MahApps issue #4554) |
| NodeNetwork Calculator crash | NodeNetwork 6.0.0 calls DynamicData methods whose signatures changed after 7.1.1; the ReactiveUI 19 stack forced DynamicData 8, so opening the window threw `MissingMethodException` | ReactiveUI/ReactiveUI.WPF 13.2.18, DynamicData 7.1.1, Splat 11.0.1, the versions NodeNetwork was built against. Every type/method reference in the output now resolves against the real .NET 11 Windows runtime |
| Window threads | Each window is created on its own thread with the constructor outside any try/catch, so one failing window terminated the app | 25 open routines now include the constructor in their existing try/catch; the other 77 are wrapped in `Window_Thread_Guard`; NodeNetwork's open has full error handling |
| Crash reporting | Unhandled errors closed the app with no trace | Global handlers write `%LOCALAPPDATA%\NX-StarWave\crash.log` and show the error |
| GZip strings | On .NET 6+, `GZipStream.Read` may return fewer bytes than asked; `DecompressString` would silently truncate | `ReadExactly` |
| Data dispatch | Four copy-pasted channel blocks; an exception also logged a misleading "Data Points" hint; `if (w != null) w.Queue.Add` could race with a window closing | One `Process_Channel` routine; `w?.Queue.Add(...)` reads the window field once |

## Verified vs not verified

- **Verified:** the full app builds on the .NET 11 SDK (11.0.100) with **0 errors and 0 warnings**, producing `NX_StarWave.exe`.
  Every assembly, type and method reference in the build output (including all third-party DLLs) resolves against the real .NET 11 Windows runtime. The processing tests (`NX-StarWave.Tests`, 47 checks) and NodifyMath engine tests (`NodifyMath.Tests`, 29 checks) pass on .NET 11.
- **Not verified:** actually running the app. It was compiled on Linux, and WPF only runs on Windows. Things to try first:
  open each window type, connect to the scope (VISA and AR488), save/load in the Waveform Player, and build a small NodifyMath network.

## Color graded FFT (persistence spectrum)

Reworked to behave like an oscilloscope / real-time spectrum analyzer persistence display:

- **Fixed display grid** (default 1000 x 400 cells, adjustable) instead of one column per FFT bin. Memory and drawing cost no longer grow with the record length (a 1M-point record used an 800 MB hit map; now 1.6 MB).
- **Connected traces**: consecutive bins are joined, so steep edges and narrow peaks are continuous lines instead of scattered dots, and when there are more bins than columns every peak is kept (min/max per column).
- **Persistence**: variable (fades with a time constant in seconds, in real time, also while acquisition is stopped) or infinite.
- **Intensity**: logarithmic by default, so rare events stay visible next to the dominant signal; optional fixed clipping in hits.
- **Scope look**: black screen, dim graticule, "Persistence (Scope)" temperature palette (rare = blue, frequent = red, busiest = white), real Hz / dB axes, optional live trace on top.
- **Every acquisition counts**: all queued waveforms are drawn into the grid; the screen redraws at most ~30 times per second.
- **Performance**: new mixed-radix FFT (`NX-StarWave.DSP/Mixed_Radix_FFT.cs`, 3-16x faster than MathNet at scope record lengths, and more accurate at 1M points), cached FFT window, no per-frame allocations, and the bitmap is built off the UI thread. A 1M-point frame went from ~1.24 s to ~72 ms (17x).

## Interpolation (sin(x)/x, linear, cubic)

- **Sinc** is now a Kaiser-windowed sinc FIR (32 taps, about 80 dB rejection) applied polyphase, like an oscilloscope's sin(x)/x
  (`NX-StarWave.DSP/Sinc_Resampler.cs`). It passes through every sample, matches band-limited signals to about 1e-4 up to 0.4 cycles/sample,
  doesn't ring at the record ends (mirror extension), and runs in O(N x factor x 32): 130k points x10 takes ~30 ms.
  The old version plotted values computed on one grid against times from another (stretched by N/(N-1), ending one sample late),
  never landed on the real samples, rang at the ends, and was O(N^2 x factor).
- **All types** now use the same output grid, X[0] + k x dx / factor, so every original sample is on it. Points past the final sample
  hold its value instead of extrapolating (the old grid ran to Stop_Time, one sample past the last point).

## NodifyMath (new window, Nodify editor)

A second node-math window built on [Nodify](https://github.com/miroiu/nodify) 7.3, opened from the **NodifyMath** button next to
NodeMath. NodeMath is unchanged and still available.

- **Nodes:** oscilloscope channels 1-4, remote channels 5-12, basic math (+ - * /), value math (6 operations), waveform shift,
  custom expressions (1-7 inputs, mXparser or MathNet.Symbolics), YT / FFT / histogram / 2-input histogram graph nodes.
  Math nodes have the status light, NaN / infinity / min / max counters, settings (name, units, time-axis input, operation)
  and buttons that open YT, histogram and FFT windows of their result.
- **Same behavior as NodeMath:** multi-input nodes compute when every input has new data with matching length and total time
  (or on any new input, Config menu); bad samples become 0 and are counted.
- **Editor:** categorized, searchable node list (double-click or drag onto the canvas), right-click "Add Node Here",
  Delete removes selected nodes, Alt+click removes a wire, wires are colored by their source node, loops are refused.
- **Layouts:** saved as `.nodify` (JSON). **NodeMath `.node` layouts load directly** (Layout > Load).
- **Shared with NodeMath:** custom expression files and the auto-loaded expression config, the Create Custom Math Expression
  window, the remote channels config file and setup window.
- Also: collapse / uncollapse all, auto layout (left to right by data-flow depth), fit to screen, background / grid colors,
  copy / save image, draw mode, output log.
- **Engine:** `Advance_Windows/NodifyMath/Engine` is WPF-free and runs all waveform processing on one background thread
  (no locks in node code). Tested by `src/NodifyMath.Tests` (29 checks, runs on any OS).

Fixes found while building it, which also apply to NodeMath:
- The expression parsers set a bad result to 0 *before* checking its type, so the NaN / infinity / limit counters
  never counted anything. They now count first.
- The Create Custom Math Expression and Remote Channels Setup windows now talk to their host window through
  small interfaces (`ICustom_Math_Expression_Node_Host`, `IRemote_Channels_Host`), so both windows can use them.

## Automatic measurements (frequency/period fixes, WaveRunner-style set)

Tested against `Sine_100MHz_All_CH.sqlite` (520 records x 4 channels, 100 MHz sine, 500 points at 2 GS/s).

| Frequency per record | Old mean | Old range | New mean | New range | New sdev |
|---|---|---|---|---|---|
| CH1 | 99.80 MHz | 99.58 - 100.02 | 100.0003 MHz | 99.86 - 100.28 | 0.017% |
| CH2 | 99.86 MHz | 99.58 - 104.37 | 100.0017 MHz | 99.89 - 100.21 | 0.021% |
| CH3 | 100.18 MHz | 99.58 - 117.41 | 100.0021 MHz | 99.91 - 100.09 | 0.023% |
| CH4 | 99.94 MHz | 99.58 - 131.93 | 100.0004 MHz | 99.84 - 100.11 | 0.021% |

What was wrong:
- **Reloaded records were 0.2% slow.** Records are stored as Start/Stop/N with Stop = Start + N x dt (the Tektronix
  parser sets Total_Time = NR_PT x XINCR), but the player, reference slots, demo mode and remote channels rebuilt the
  time axis with `Linspace(Start, Stop, N)`, which spaces points (Stop - Start)/(N - 1) apart. Every reloaded record was
  stretched by N/(N - 1): 99.80 MHz instead of 100.00 MHz at 500 points. New `Helpful_Functions.Sample_Times` is used instead.
- **No hysteresis.** The threshold had no band, so noise on an edge crossed it several times: CH4 read up to 131.9 MHz.
- **Fake first edge.** A record that started above the threshold counted sample 0 as a rising edge. With only two
  edges that sample was used in the result.
- **Crossing times snapped to samples.** Crossings used the first sample past the threshold, so each edge was up to
  one sample interval (0.5 ns = 5% of the period here) late.
- **Mid level from Max/Min.** One noise spike moved the threshold.
- Small: `Value_SI_Prefix` compared with `== double.NaN`, which is never true.

New engine (`Auto_Measurements/Engine`, WPF-free):
- Top/Base from a histogram (flat levels of pulses and square waves) with fallback to Max/Min for sines and triangles.
  Reference levels are 10/50/90% (or 20/50/80%) of Top - Base.
- Edges at the mid level with a hysteresis band (default 10% of amplitude), crossing times linearly interpolated.
- Record period = least-squares slope through all rising and falling edge times. Per-cycle values feed the statistics.
- Measurements: Frequency, Period, Width +/-, Duty +/-, Rise 10-90, Fall 90-10, Rise 20-80, Fall 80-20, Slew rate +/-,
  Delay, Cycles, Rising/Falling edges, Pk-Pk, Amplitude, Top, Base, Max, Min, Mean, Cyclic mean, Median, RMS,
  Cyclic RMS, Std dev, Cyclic std dev, Overshoot +/-, Area, Cyclic area, Points.
- The old `Period(...)`/`Frequency(...)` calls now use the engine, so the Information tab and every YT window are fixed too.

Statistics table (also the gated measurements table):
- Right-click > **Measurements** picks any of the above (Default set / All). New tables remember the last selection.
- Right-click > **Measurement Settings**: reference levels, hysteresis, Top/Base method. Changing them resets statistics.
- Count/Mean/Min/Max/Stdev have one value per waveform, as before. Measurement Settings > Statistics of timing
  measurements > Every cycle makes timing measurements add every cycle instead (like the scope's "num"), so one 25-cycle
  waveform then gives a count of 24 periods. Value is always the current waveform.
- Invalid results (e.g. no edges) show `---` and are left out of the statistics; before, they were added as 0.

Note on the recording: CH1 record 139 (0-based) has one cycle about one sample (0.47 ns) short on both its rising and
falling edges, while every other cycle in it is 10.00 +/- 0.03 ns. That is in the data, probably a dropped sample, so that
record reads 0.28% high. It is the worst CH1 result in the table.

Tests: `dotnet run -c Release -- --sqlite <file>` in `src/.Net_11.0/NX-StarWave.Tests` adds the recording comparison.

## Scope Display (WaveRunner-style window, NodifyMath node)

NodifyMath > YT Graphs > **Scope Display (4 inputs)**. Wire up to four waveforms into C1-C4 and press the graph button.

- **Grids** are AvalonDock documents. Drag a grid's tab to split the area, stack grids as tabs, or float a grid in its
  own window. Display > Arrange grids: Single, Dual (C1+C2 / C3+C4), Quad (one input per grid), Tabs.
  Display > New grid; right-click a grid to choose its inputs, zoom, center on the trigger, or close it.
- **Each grid** is 10 x 8 divisions with its own timebase. Wheel = time/div (1-2-5) around the pointer,
  drag = move in time, double-click = whole record. Mouse readout of time and every trace's value.
  Ground markers (1-4) on the left edge, trigger point (t = 0) on the top edge.
- **Traces:** min/max per pixel column when zoomed out (a 1-sample glitch on a 1M-point record still shows),
  sin(x)/x reconstruction when there are fewer samples than pixels (Display > Interpolation).
- **Channel boxes** (C1-C4): wheel = volts/div, Ctrl+wheel = offset, click for options. Volts/div and offset are
  per input, shared by all grids, like a scope. Auto Setup rescales everything.
- **Timebase box:** the active grid's time/div, center time, samples and sample rate.
- **Measurements:** P1-P8 with value / mean / min / max / sdev / num / status, from the same engine as the statistics
  table. Click a header to pick the measurement and source. Clear Sweeps resets the statistics.
- **Stop / Run** freezes the display. File: save / load layouts (`.scopelayout`), reset, save a PNG of the window.
  Every window opens with the default layout; nothing is saved unless you use File > Save layout, and closing the
  window drops its waveforms, grids and statistics.
- Inputs use a "latest waveform" mailbox, so a fast source can't build up a queue behind the display.

Code: `Advance_Windows/Scope_Display` (`Core` is WPF-free and tested in `NX-StarWave.Tests`; the node is
`Graph_Kind.Scope_Display` and is tested in `NodifyMath.Tests`).

## NodifyMath polish (look and bug fixes)

Look:
- Nodes have a colored header and a dark body with light text, so labels stay readable whatever the node color.
- Connectors are ringed in their node's color. Wires take the source node's color, with a dark outline and an arrow
  at the input. A dashed accent line shows a wire being dragged, and selected nodes get an accent border.
- Dot grid canvas (dot every 20, faint line every 100). Minimap at the bottom right (View > Minimap; drag it to
  move around, wheel to zoom), node/wire count and zoom at the bottom left, and a hint on an empty canvas.
- View menu (zoom in/out, 100%, fit) and Arrange menu (was Debug). The node list has category headers with counts.
- Right-click a node for node actions: expand/collapse, settings, open graphs, disconnect all, delete.
- The output log is readable on the dark theme and keeps the newest entries (Output Log > Keep Last).

Bugs fixed:
- Save / Copy Image ran Measure/Arrange on the editor at (0, 0) and nudged a grid row to undo it, ignored display
  scaling, and always wrote PNG data even into .jpg / .bmp files. Draw-mode Copy could crash on a busy clipboard.
- Remote channels: an unreachable server logged an error for every channel about 100 times a second. It is now
  logged once and retried every second. An exception after the window closed could escape the async poller.
- Draw mode: typed pen sizes were ignored; a custom highlighter color was opaque instead of see-through.
- Auto Layout used guessed node sizes; it now uses the real ones.

## FFT library (NX-StarWave.DSP) and scope-style FFT

All FFT math now lives in one class library, `NX-StarWave.DSP` (net11.0, no WPF), used by the FFT, FFT + Waveform,
FFT Waterfall, Color Graded FFT and Anytime FFT windows and the Waveform Calculator FFT panel. The six copies of window
generation, FFT, scaling, phase and averaging code (and `Fast_Spectrum`) are gone.

- **`Spectrum_Processor`**: one call per record does what a scope's FFT math channel does: pick the FFT length, window,
  real FFT, RMS scaling, power averaging or max hold, dB/linear, phase. Buffers, the FFT plan, the window and the
  frequency axis are reused; results are double-buffered so the graph can draw the previous spectrum while the next one
  is computed. No buffers are allocated per record.
- **Scaling** (as on LeCroy / Keysight / R&S scopes): single-sided RMS spectrum, |X| / sum(window), x sqrt(2) above DC,
  so a 1 Vrms tone reads 1 Vrms / 0 dBV with every window and DC reads its value.
- **FFT length** (new "FFT Length" menu): whole record (default, as before), zero-pad to the next power of two, or a fixed
  1k to 4M points. A shorter FFT uses the middle of the record (around the trigger); a longer one zero-pads, which
  interpolates the spectrum without improving resolution. The information tab shows the length used and the RBW.
- **Windows**: the existing 12 plus **Flat Top** (5-term, reads a tone between bins to within 0.01 dB). Window menus are
  built from one list (`FFT_Menus`), with ENBW in the tooltips. RBW = ENBW x fs / samples used.
- **Averaging** ("FFT Average" menu): Off / RMS average / Max hold. RMS averaging is progressive (plain mean of the
  first N records, then exponential with weight 1/N), like a scope, using one buffer: the old code kept every one of the
  last N spectra in 2-D arrays and summed them all every frame (800 MB and 68 ms per frame for 100 averages of a 1M
  record, now 4 MB and 1 ms). Changing the window, length, count or sample rate restarts the average.
- **Phase** is now referenced to the trigger (t = 0), as scopes do, instead of to the first sample, so it no longer
  depends on the horizontal position. Bins below the threshold read 0 as before.
- **Real FFT**: even lengths are packed into a half-length complex FFT. With the reused buffers, one Hann spectrum of a
  1M-point record takes 60 ms instead of 726 ms and allocates nothing instead of 116 MB (`NX-StarWave.Tests --bench`).
- **FFT + Waveform**: the time waveform is double-buffered instead of re-allocated every record; "Show FFT Window Data"
  shows the samples the FFT actually used.
- **FFT Waterfall**: the history scrolls with one block move instead of copying two 100-row arrays per record, and is at
  most 4096 columns wide (each column is the highest bin it covers): a 1M-point record used to need 800 MB of `double?`.
- **Long records, up to 500M points** (FFT lengths up to 2^29 = 536,870,912):
  - Four-step FFT (`Large_FFT`) from 2M points: N = N1 x N2 done as cache-sized column and row FFTs on all cores,
    in place, with the final transpose skipped (bins are read through a position map). A 500M-point real FFT needs
    one 4 GB complex buffer (the Stockham FFT needed a second one, and the old code also kept window, windowed copy,
    bin buffer and twiddle arrays of the full length).
  - Windows are computed on the fly (`Window_Shape`, MathNet's formulas, checked to 1e-13), so no window array.
  - Bins are produced in parallel blocks straight from the FFT buffer into the magnitude array; one frequency axis
    is shared by both result buffers; above 4M bins results are single-buffered.
  - Memory for a 500M-point record: 4 GB FFT buffer + 2 GB magnitude + 2 GB frequency (+2 GB each for phase and
    averaging). Running out of memory frees everything and logs how much the chosen length needs.
  - Long lengths that cannot be split (odd, or a prime factor above 7) are padded to the next fast length (e.g.
    100,000,001 -> 100,018,800, +0.02%); records longer than 2^29 use their middle 2^29 samples (shown in the
    information tab).
  - Drawing: above 1M bins the graphs show the highest bin of 4096 groups across the visible range, recomputed on
    zoom/pan (`Spectrum_View`); FFT + Waveform draws the record's min/max envelope (`Waveform_View`) and no longer
    copies the record. Display interpolation is skipped above 1M bins. Color graded: dense spectra are binned per
    column in parallel; the live trace is decimated.
  - Peak tables (`Peak_Search`): one pass, no copies of the gated range, largest peaks first (they used to be the
    first 10 from the left, and the LINQ window scan took minutes on long spectra).
  - Radix-5 butterfly added (scope lengths like 100M = 2^8 5^8 were using the generic butterfly): 2x faster.
  - Measured in a 2-core test container: 100M points 4.5 s, 134M 6 s per record; a 250M-point complex FFT (the 500M
    real case) 14 s and 4.05 GB (`NX-StarWave.Tests --huge`). A 16-core desktop should be several times faster.
- Fixed: the Waveform Calculator and Anytime Waveform window lists had a stray "Waveform" entry, so picking "Triangular"
  gave a rectangular window. "Flat Top" was added to those lists and to the YT window's Anytime FFT list.
- Tests (`DSP_Tests.cs`): real FFT vs MathNet on 207 lengths, window coefficients vs MathNet, tone amplitude for all 13
  windows, scalloping, noise power vs ENBW, zero padding and truncation, RBW, averaging, max hold, trigger-referenced
  phase, double buffering and allocations.

## Waveform windows (YT, multi-channel YT, XY, Anytime Waveform)

- **No copies of the record.** The YT, four multi-channel YT layouts and XY windows used to copy every record into
  their own arrays, in place, while the graph might be drawing them. They now use the record's arrays directly
  (records are shared read-only between windows; nothing writes to them).
- **Drawing long records** (`Graph_Shared.Waveform_View`): above 1M points each trace is the min/max envelope of
  4096 groups over the visible time range, redone on zoom/pan, so a glitch one sample wide still shows. Used for the
  main trace, the zoom overview, every channel of the multi-channel windows, the XY window's time traces and the
  Anytime Waveform.
- **Measurements**: mean, max, min, pk-pk and RMS in one parallel pass (`Waveform_Statistics`) instead of one pass
  each.
- **Averaging** (YT): scope-style running average in one buffer (`Waveform_Averager`, mean of the first N records,
  then weight 1/N). The old class kept N full copies of both X and Y and summed all of them every record (16 GB and
  2G additions per record for 100 averages of 10M points; now 240 MB and 16 ms). X is no longer averaged. Averaging
  restarts when the record length or timebase changes.
- **Persistence** (YT): the last ten records are a ring of references; the old code copied all ten (twenty arrays)
  down one level on every record. Records over 1M points keep an 8k-point envelope per level.
- **Gated measurements / peaks / highest points**: gate found by binary search, measured in place (the analyzer and
  statistics table take a sample range) instead of copying the gate; peaks and highest points use `Peak_Search`
  (largest first). The same binary search is used in the FFT windows' gates.
- **XY windows** worked only up to 2,001 points (longer records plotted five zeros). Any length now; records over
  262k points are drawn as every k-th sample pair (logged once), and the two channels are cut to the shorter one.
- **Reference waveforms** stored a reference to the live array, so a saved reference kept changing with new records;
  they now keep a snapshot.
- Interpolation is skipped above 1M points (YT) and above 64M interpolated points (Anytime Waveform, with a message).
- The unused N x K `Waveform_Averaging` class was removed.

## Histogram windows (Histogram, Histogram 2 Inputs, Anytime Histogram, data-log histogram, calculator panel)

- **Counting** (`Waveform_Histogram`): exact counts in two parallel passes, the same buckets as MathNet's Histogram
  (checked identical, values on edges included). MathNet built a Bucket object per bin, placed each sample by binary
  search and allocated 800 MB for a 20M-point record: 1.9 s -> 0.13 s.
- **Continuous mode** kept every sample ever received (growing without limit: ~4.8 GB after a minute of 1M-point
  records at 10/s), copied all of them into a new array every record and rebuilt the histogram from all of them. It
  now counts each record into 2^20 fine bins (8 MB, fixed) whose range doubles when needed without losing counts; the
  buckets span the exact min/max of all data. About 1 sample in 10,000 near a bucket edge lands in the neighbouring
  bucket. Changing the bucket count re-buckets the accumulated data. The old code could also index past its buffer
  when a record was longer than 1M points.
- **Calculator histogram panel, continuous**: it re-added *all* accumulated samples on every evaluation, so older
  samples were counted many times over; fixed (same counter). Saving data writes the latest evaluation.
- Records are read in place (no copies of X/Y); single-record windows skip records that queued up behind the newest.
- The information tab shows mean and standard deviation (of all data in continuous mode) and the record count.
- Bar plot error/offset arrays are allocated once per bucket count instead of twice per redraw; saving data no longer
  copies the record first.

## Suggested next steps

1. Move `Peaks_Finder`, FFT computation and averaging into shared classes (three identical 1,123-line `Peaks_Finder.cs` copies remain).
2. Replace the polling timers with `BlockingCollection.GetConsumingEnumerable()` consumer threads.
3. Give display windows a "latest frame only" mailbox instead of unbounded queues.
4. Two-channel measurements (skew, phase, delay between channels) on top of the measurement engine.
5. Scope Display: cursors, persistence, and zoom/math traces.
