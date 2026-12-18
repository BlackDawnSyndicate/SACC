# Phase G — platform decision & cross-platform 3D spike

**Status:** decision brief, awaiting go/no-go. No view-layer code changed.
**Date:** 2026-12-17. **Supersedes the assumptions in** `twinkly-gathering-jellyfish.md` §3 (Decision 0) and §5 (terrain), which were written before the 2026 library landscape was checked.

Phase G is a *decision and research* milestone, not a code slice. Its job is to (1) settle the platform
fork that gates the back-half phases (docking, 3D terrain), and (2) scope the single hardest piece —
cross-platform 3D — before Phase H/I commit to it. This brief records what the research found, what it
changes, and the recommendation. It does **not** start a migration; that is the user's call.

---

## 1. What the roadmap assumed, and what changed

The original plan (Decision 0) weighed three paths — **A** stay WPF, **B** migrate to Avalonia now,
**C** decouple now and migrate deliberately — and recommended **C**. The research confirms C and sharpens
it, with three concrete updates:

| Plan assumption (then) | Finding (2026) | Effect |
|---|---|---|
| Avalonia **11** + Dock is the cross-platform docking story | Avalonia is now **v12**; the **Dock** library (wieslawsoltes, MIT) tracks it, with a `.v11` lane for Avalonia 11.3.20. JSON/XML/YAML/protobuf layout serialization. | The Phase-H docking story is *more* mature than assumed. Good. |
| 3D "custom **Silk.NET/OpenGL or SkiaSharp**" renderer under B/C | **SkiaSharp is 2D only** — overlay, not a 3D terrain engine. The real DIY path is **Silk.NET** (GL/Vulkan bindings) or a Veldrid fork. | Drop SkiaSharp from the 3D options. Silk.NET/OpenGL is the DIY path. |
| HelixToolkit is the 3D answer "if A" (WPF) | HelixToolkit 3.1.2 has a `HelixToolkit.Avalonia.SharpDX` package, but the backend is **SharpDX = DirectX 11 = Windows-only**. A Vulkan next-gen engine is "in progress," no ship date. | HelixToolkit does **not** yet give cross-platform 3D. It stays a Windows-only option. |

Two further findings that bear on the decision:

- **Avalonia XPF** (the commercial binary-compat shim that would let the current WPF run cross-platform
  without a port) is **€9,500–€29,500 per application, perpetual**. For a GPLv3 hobby project that is a
  non-starter — **XPF is ruled out.** The port, if we do it, is a real port.
- Avalonia's *own* 2026 "WPF Modernization" post argues that for many production WPF apps the right answer
  is often to **stay on WPF**. Vendor self-interest cuts the other way, so that's notable coming from them —
  it reinforces not doing a big-bang rewrite.

---

## 2. Migration cost, grounded in SACC's code

- **`Sacc.Core` — zero cost.** Already pure .NET, portable, xunit-tested, no WPF reference. Every phase
  A–F (intel substrate, layers, temporal, watchbox/BDA, analytics, LOS/viewshed) lives here. This is the
  payoff of the Core-first sequencing: **the valuable half is already cross-platform.**
- **`Sacc.App` — the real work, concentrated in two places:**
  - **`MapView`** is hand-rolled immediate-mode rendering (`OnRender` + `DrawingContext` + `StreamGeometry`
    + `FormattedText` + frozen brushes/pens). Avalonia has an equivalent `Render(DrawingContext)` path, but
    the geometry/text/brush APIs differ enough that MapView is a **line-by-line port, not a recompile.**
    It is the single biggest UI migration risk. (S-001's "no per-render allocation" discipline ports with it.)
  - **Win32 / platform input** — GameLink's clipboard + `SendInput` chat injection, global hotkeys, the
    `MinimapWindow` interop, window geometry. These are **Windows-specific** and would need a per-platform
    abstraction (or stay Windows-only behind an interface) — SCUM itself is Windows/console, so the *game
    link* staying Windows-only is defensible even in a cross-platform SACC.
  - The rest (tabs, lists, settings, commands, MVVM) is mechanical XAML→AXAML + `CommunityToolkit.Mvvm`,
    which our `ObservableObject`/`RelayCommand` already resemble.

**Read:** the Core is free; the App port is bounded but non-trivial, and MapView is where the hours go.

---

## 3. Cross-platform 3D — the spike finding

The plan flagged 3D terrain as "the single hardest piece." The research confirms there is **no turnkey,
free, cross-platform 3D option** today:

- **HelixToolkit** — not cross-platform yet (DX11/SharpDX). Fine *if we stayed WPF*, dead end for portability.
- **Commercial engines** (e.g. Ab4d.SharpEngine, Vulkan, desktop+mobile) — real and capable, but
  commercial, and licensing vs **GPLv3** is unverified and likely a clash/cost. Deferred, not chosen.
- **DIY Silk.NET/OpenGL** (or a maintained Veldrid fork — NeoVeldrid on Silk.NET, Veldrith on .NET 10) —
  the portable path, but *we* write the terrain renderer. This is the "hardest piece" in concrete form.

**Therefore the 3D decision is decoupled from the view-framework decision**, and sequenced:

1. **2.5D first (platform-neutral, no new deps, reversible).** Tilt + rotate + hillshade over the *existing*
   affine projection in the current MapView. The prerequisite — bilinear terrain — **already shipped in F1**
   (`GroundGrid.AtBilinear`). This de-risks Phase I, ships visible value, and commits to nothing.
2. **True 3D later, via DIY Silk.NET/OpenGL**, spiked on its own once the platform path is chosen — never
   HelixToolkit (not portable) and not a commercial engine (GPLv3/cost) unless the user accepts those terms.

---

## 4. Recommendation

**Confirm Decision 0 = C, with the 3D path pinned to 2.5D-then-DIY:**

1. **Hold the line on portability now (zero cost, do immediately):** keep adding *no* Windows-only
   dependencies; keep all new capability in `Sacc.Core` or MVVM-only. (We have been — A–F already comply.)
2. **Treat the Avalonia + Dock migration as its own scheduled milestone**, taken deliberately *before* the
   docking (Phase H) and 3D (Phase I) phases — not now, not big-bang. Host existing tabs inside the dock
   manager first (the plan's own "avoid a big-bang shell swap").
3. **Do 2.5D terrain in the current WPF MapView first** (Phase I's cheap half), independent of the platform
   call, because it needs no new platform and no new dependency.
4. **Rule out Avalonia XPF** (cost) and **HelixToolkit-for-portability** (not cross-platform). Keep a
   commercial 3D engine only as a user-accepted fallback.

**The one genuine decision for the user** is the *timing and commitment* of the Avalonia port: schedule it
as the next milestone, or keep deferring it while we continue shipping portable Core value (and optionally
the platform-neutral 2.5D terrain) on WPF. Everything else above follows from C regardless.

---

## 5. Proposed next action (bounded, reversible)

No big commitment is needed to make progress. The lowest-risk, highest-signal spike that gambles on nothing:

- **Option 1 — 2.5D terrain spike (recommended):** add a tilt/rotate/hillshade pass to the existing MapView
  over `AtBilinear`. Platform-neutral, visible, reversible, de-risks Phase I. No Avalonia commitment.
- **Option 2 — Avalonia shell spike:** stand up a throwaway Avalonia + Dock project hosting *one* existing
  view, to measure the real port friction (especially a slice of MapView) before committing Phase H.

Either is a genuine Phase-G research spike. Option 1 ships value on the current stack; Option 2 buys
certainty about the port cost. They are not exclusive.
