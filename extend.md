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

---

# Sessió 2026-11-15: v1.2.0

## Detecció automàtica de límits

- [x] Des del 2026-11-09 l'API retorna `"five_hour": null` (el pla no té límit de sessió de 5h); `seven_day` continua present. Un bucket `null` vol dir que el límit no aplica; `{0%, resets_at: null}` vol dir que encara no ha començat cap finestra.
- [x] `UsageSnapshot.HasSessionLimit` / `HasWeeklyLimit` (per defecte `true` per compatibilitat amb l'historial antic). Funciona en les dues direccions.
- [x] La fila que no aplica s'amaga (vista compacta, expandida, gràfic i llegenda) i apareix una nota explicativa.

## Icona del tray

- [x] Percentatge al centre de l'anell (abans un punt verd). Segoe UI Bold amb grid-fitting (triada per l'usuari després de comparar 11 fonts; Tahoma era més nítida però els dígits s'enganxaven), mida ajustada perquè "88" càpiga dins l'anell, halo fosc d'1 px, "!" quan és 100% i no hi cap.
- [x] Mostra la sessió si el pla en té; si no, el setmanal.
- [x] Mida segons el DPI del sistema (16/20/24/32) en comptes d'escalar un 16x16.
- [x] Anell gris quan les dades són antigues (offline).

## Bugs trobats

- [x] **Tempesta de redibuixats**: `LoadHistory` feia Clear + ~9.500 Add sobre una ObservableCollection i cada Add redibuixava el gràfic (cada poll). Ara una sola notificació, i només es dibuixa amb el flyout expandit i visible.
- [x] **Sessió caducada mai detectada**: el fetch del WebView convertia 401/403 en cadena buida. Ara es passa l'status; un 403 només compta si el cos és JSON (un challenge de Cloudflare és HTML).
- [x] **`(int)(0.29 * 100) == 28`**: arrodoniment en lloc de truncament (`UsageSnapshot.ToPercent`).
- [x] **debug.log de 91 MB**: rotació a 1 MB (`debug.old.log`); el JSON cru només es registra quan canvia la forma de la resposta.
- [x] **Dues entrades a Run** (`Claude Usage Taskbar` de l'instal·lador i `ClaudeUsageTaskbar` del toggle): ara totes dues parts fan servir la de l'instal·lador i el toggle llegeix l'estat real del registre.

## QoL

- [x] "Refresh now" (menú del tray, botó ↻, F5) i "Open usage page" al menú del tray.
- [x] Refresc automàtic en tornar de suspensió.
- [x] Compte enrere i "Updated Xm ago" actualitzats cada 30 s; avís "Offline" si les dades són antigues.
- [x] Marcador de ritme a cada barra + projecció ("at this pace, limit in ~2d 6h").
- [x] Historial comprimit (un tram pla = 2 punts) i en memòria: 2,27 MB / 9.578 punts → 98 KB / 405 punts.
- [x] Gràfic: colors del tema (abans etiquetes blanques invisibles en mode clar), etiquetes horàries per a 5h/1d, missatge quan no hi ha dades.
- [x] Una segona execució obre el flyout de la instància activa en lloc del MessageBox "already running".

## Límits per model (Fable)

- [x] La resposta ara inclou `limits[]`: `weekly_all` (= `seven_day`) i `weekly_scoped` per model (Fable al 36%, `is_active: false`, significat no documentat). `weekly_scoped_shares[]` hi enllaça per índex: Fable ha gastat el 18% del límit setmanal i en pot gastar fins al 50% (18/50 = 36%).
- [x] Parsing defensiu (`UsageSnapshot.ParseScopedLimits`): tot opcional, una entrada amb forma inesperada se salta sense trencar el poll. Genèric: qualsevol límit amb `scope.model` o `scope.surface` surt com a barra pròpia.
- [x] Flyout: barra FABLE sota WEEKLY (amb marcador de ritme i tooltip que explica la relació amb el setmanal), fila a la taula expandida i projecció.
- [x] Tooltip del tray: línia "Fable: 36%" (amb compte enrere només si el reset difereix del setmanal). Amb el límit de 127 caràcters, primer cau la nota i després les línies de model; l'estat "Offline" sempre es manté.
- [x] Alertes de llindar també per a Fable.

## Idees pendents

- `seven_day_breakdown` per superfície (Claude Code / Chats / Cowork) es podria mostrar al tooltip de la barra setmanal.
- Línia de Fable al gràfic d'historial (les dades ja es guarden a cada snapshot).

## Smoke test manual (v1.2.0)

1. Instal·la `installer/output/ClaudeUsageTaskbar-v1.2.0-Setup.exe` → la icona mostra el % setmanal amb l'anell del color corresponent.
2. Hover → tooltip amb la línia setmanal, "Fable: 36%" i "No 5-hour limit on this plan".
3. Flyout: fila WEEKLY + barra FABLE + nota; marcador de ritme a cada barra; el tooltip de FABLE explica el 18% del setmanal / 50% permès.
4. ↻ / F5 → "Refreshing..." i després "Updated just now".
5. Desconnecta la xarxa més de 5 min → text groc "Offline, updated Xm ago" i anell gris al tray.
6. Torna a llançar l'app des del menú Inici → s'obre el flyout, sense diàleg.
7. Settings: "Launch at startup" reflecteix l'estat real; desactiva/activa i comprova que a `HKCU\...\Run` només hi ha `Claude Usage Taskbar`.
8. Tema clar → etiquetes del gràfic llegibles.
