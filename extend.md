# Extend — Tracking de fixes post-anàlisi

Sessió iniciada 2026-04-20. Llista ordenada per prioritat (crashes → UX → robustesa → cleanups). Marcat `[x]` quan fet.

## Bugs crítics (causen els símptomes reportats)

- [x] **#1 HICON GDI leak** — `TrayIconManager.cs:106,126`
  - `Icon.FromHandle(bmp.GetHicon())` no allibera l'HICON; cada poll fuita un handle.
  - Fix: `[DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr);` cridat abans de `Dispose()` del wrapper antic.
  - També al `Dispose()` final del manager.

- [x] **#2 AlwaysOnTop no aplicat** — setter ara assigna `Topmost`.
- [x] **#3 Tray-click toggle race** — reutilitza FlyoutWindow amb `Hide()`/`Show()` + timestamp anti-reopen (300ms).

## Bugs de robustesa

- [x] **#4 PositionFlyout carrera amb layout** — primera posició a `ContentRendered`; també reposiciona en `Show()` com a fallback.
- [x] **#5 DPI multi-monitor** — `GetDpiForMonitor` del monitor destí (Shcore.dll) en comptes de DPI de la finestra.
- [x] **#6 async void handlers sense try/catch** — try/catch global a `OnNavigationCompleted` i `OnSourceChanged`.
- [x] **#7 BrowserApi timeout/unsubscribe race** — `Task.WhenAny(tcs, Task.Delay(cts))` + `finally` que sempre desuscriu.

## Cleanups

- [x] **#8 Mutex prefix** — `Local\ClaudeUsageTaskbar_SingleInstance`.
- [ ] **#9 ShowActivated="False"** — NO aplicat: trencaria el tancament per click-away (Deactivated no es dispara si no s'activa). El focus robat és inevitable perquè l'usuari acaba d'interactuar amb el tray.
- [x] **#10 NotifyIcon.MouseClick** — canviat a `MouseClick` amb `MouseEventArgs` directe.
- [x] **#11 `PrimaryScreen!`** — fallback a `AllScreens.FirstOrDefault()`.
- [x] **#12 `_mutexOwned` static innecessari** — eliminat; `OnExit` fa try/catch.

## Verificació final

- [x] **#13 Build verda** — `dotnet build`: 0 warnings, 0 errors.

## Notes

- El log de polling no mostra crashes visibles — les fallades són a la capa UI (HICON leak o async void a LoginWindow).
- SecondBrain no té contingut WPF, no hi ha cross-reference aplicable.
- No es toca `FlyoutViewModel.Update` (hardcodes de 5h/7d): l'API no retorna window length, el hardcode és documentat per Anthropic.

## Icona de l'app

- [x] **IconGen** — renderitzat detallat (gradient bg, glow darrere l'arc, dot amb gradient, rim subtil) aplicat a totes les mides ≥24. Abans només a ≥48, per això el 32×32 de la llista d'apps es veia pla mentre l'instal·lador (256×256) es veia ric.
- [x] **app.ico regenerat** — `dotnet run --project tools/IconGen` → 7 mides (16/20/24/32/48/64/256).
- [x] **exe recompilat** amb `--no-incremental` perquè el `<ApplicationIcon>` s'embedeixi al binari nou.

> Nota per a l'usuari: Windows guarda cache d'icones. Si el Start menu encara mostra l'antiga, executa `ie4uinit.exe -show` o reinicia l'explorer.exe per forçar refresc.

## Smoke test manual pendent

Abans de tancar la sessió, verifica manualment (no es pot automatitzar des d'aquí):

1. Llança l'app amb sessió guardada → la icona del tray apareix.
2. Clic esquerre al tray → flyout apareix a la cantonada inferior-dreta del monitor configurat.
3. Clic esquerre al tray de nou → flyout s'amaga (abans re-obria).
4. Clic fora del flyout (amb AlwaysOnTop=false) → s'amaga; clic tray torna a mostrar.
5. A Settings activa AlwaysOnTop → el flyout es queda sobre d'altres finestres; clic fora no tanca.
6. Toggle expand/collapse → el flyout creix cap amunt sense sortir de pantalla.
7. Deixa l'app corrent una hora amb poll=30s → sense leak visible a Task Manager (GDI Objects estable).
