# RAM log

Idle memory after each feature. Measured as Task Manager's "Memory" column
(private working set), Release build, window open and idle for 25 seconds.

| Date       | Step / feature                                             | Idle RAM | CPU idle |
|------------|------------------------------------------------------------|----------|----------|
| 2026-12-17 | v0.1 step 1: Core + theme engine + Blur + test window      | ~37 MB   | 0%       |

Notes for step 1:
- About 5 MB of that is the three decorative color glows behind the test card.
  Without them the window idles at about 32 MB.
- Lumen.Dock.dll is not loaded at all while the Dock is off (lazy loading works).
