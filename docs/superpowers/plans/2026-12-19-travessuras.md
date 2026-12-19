# Travessuras: plano de implementação

> **Para agentes:** use superpowers:subagent-driven-development. As Tasks 1 e 2 são independentes. A Task 3 depende das duas e mexe no `MainWindow`, então só roda depois que o RAIO-X parte 2 (Task D) estiver mergeado.

**Objetivo:** duas travessuras opcionais no estilo "pet bagunceiro", desligadas por padrão:
1. **Roubar o mouse:** quando o cursor passa na barra de tarefas perto do pet, ele agarra o cursor e o arrasta por um ou dois segundos.
2. **Carregar ícone da barra:** o pet pega uma cópia visual de um botão da barra de tarefas, um print dele, anda com ela e devolve. A barra real nunca é alterada.

**Arquitetura:**
- A lógica de cada travessura fica numa máquina de estados pura, sem WPF nem Win32, testável com xUnit.
- Wrappers finos fazem o I/O real: cursor via `user32` e botões da barra via UI Automation.
- O `MainWindow` só chama `Update(...)` por frame e aplica o resultado.
- Para desenhar a cópia, reusa a `IconOverlayWindow` que já existe (`ShowAt(x, y, bitmap)` e `HideOverlay()`).

**Stack:** C# .NET 8, WPF, `System.Windows.Automation` (UIAutomationClient e UIAutomationTypes), xUnit.
**Spec:** este documento. Pedido do usuário em 2026-12-19: "roubar o mouse se passar o mouse dentro da barra de tarefas" e "arrastar as coisas da barra de tarefas", tudo ligável na configuração.

## Restrições globais
- **Padrões:** as duas travessuras vêm **desligadas** (`false`), e um config sem a seção `mischief` carrega os padrões. O `GameplayConfig` já inicializa com `= new()`, então não precisa de migração.
- **Nunca agir com:**
  - app em tela cheia no monitor do pet (`FullscreenService`);
  - app pausado;
  - "Bloquear spawns" ligado;
  - pet sendo arrastado ou caindo;
  - combate ou captura ativa.
- **Roubar o mouse:**
  - nunca prende o cursor com `ClipCursor`;
  - só usa `SetCursorPos` no máximo uma vez por frame;
  - solta na hora quando o usuário clica ou quando o cursor real se afasta mais de 40 px da posição que o pet colocou, ou seja, quando o usuário "briga".
- **Carregar ícone:**
  - não move, não clica e não reordena nada na barra real;
  - só faz captura de tela da área do botão.
- **Estilo:** commits em português, no formato `feat: ...`, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **Antes de compilar no worktree:** copie `D:\Projetos\PokeBar2\Assets\Final\*.json`, que está no gitignore e não pode ser commitado.
- **Encerramento:** build com 0 erros e `dotnet test tests/Pokebar.Tests` passando 100%.

## Pontos de atenção na revisão
1. O usuário mexe o mouse para fugir durante um roubo: o pet solta na hora e não reagarra antes do cooldown.
2. O pet está na barra de um monitor e o cursor na barra de outro: o roubo não dispara, porque só vale na barra em que o pet está.
3. A barra está em auto-hide (oculta) ou não tem nenhum botão, ou a UI Automation falha ou demora: a travessura é pulada sem exceção e sem travar o frame. Para isso, o UIA roda fora da UI thread e o resultado fica em cache por 30 s.
4. Um jogo entra em tela cheia no meio da travessura: o roubo é cancelado na hora, e a cópia é devolvida ou escondida no mesmo frame.
5. O app fecha durante a travessura: o cursor fica livre e o overlay some, sem deixar janela órfã.

---

### Task 1: config e roubo do mouse (lógica e interop)

**Arquivos:**
- Modificar: `Pokebar.Core/Models/GameplayConfig.cs`, adicionando `public MischiefConfig Mischief { get; init; } = new();` em `GameplayConfig`.
- Criar:
  - `Pokebar.Core/Models/MischiefConfig.cs`, ou a mesma definição no fim de `GameplayConfig.cs`, seguindo o padrão do arquivo;
  - `Pokebar.DesktopPet/Mischief/MouseStealController.cs`;
  - `Pokebar.DesktopPet/Interop/CursorInterop.cs`.
- Teste: `tests/Pokebar.Tests/MouseStealControllerTests.cs`.

**Interfaces:**
- **Produz** `record MischiefConfig`, com estes valores exatos:

  | Campo | Tipo | Padrão |
  |---|---|---|
  | `MouseStealEnabled` | `bool` | `false` |
  | `MouseStealChance` | `double` | `0.35`, chance por entrada do cursor na zona |
  | `MouseStealTriggerRadiusPx` | `double` | `120` |
  | `MouseStealDurationSeconds` | `double` | `1.5` |
  | `MouseStealCooldownSeconds` | `double` | `90` |
  | `MouseStealReleaseDistancePx` | `double` | `40` |
  | `TaskbarCarryEnabled` | `bool` | `false` |
  | `TaskbarCarryFrequency` | `string` | `"rarely"`, mesmas opções e chances do `DesktopIconConfig.Frequency` |
  | `TaskbarCarryDistancePx` | `double` | `250` |
  | `TaskbarCarryWalkSpeed` | `double` | `40` |

- **Produz** `sealed class MouseStealController(MischiefConfig cfg, Func<double> random)`:
  - `MouseStealState State { get; }`, com o enum `MouseStealState { Idle, Stealing, Cooldown }`;
  - `(double X, double Y)? Update(double dt, MouseStealInput input)`: devolve onde pôr o cursor neste frame, ou `null` para não mexer;
  - `void Cancel()`: volta para `Cooldown`.
- **Produz** `readonly record struct MouseStealInput`, com:
  - `double CursorX`, `double CursorY`;
  - `double PetX`, `double PetY`, o centro do pet em px de tela;
  - `bool CursorOnPetTaskbar`;
  - `bool UserClicked`;
  - `bool Blocked`, que junta tela cheia, pausa, bloqueio de spawns, arrasto e combate.
- **Produz** `static class CursorInterop`:
  - `bool TryGetCursorPos(out int x, out int y)`;
  - `void SetCursorPos(int x, int y)`;
  - `bool IsLeftButtonDown()`, via `GetAsyncKeyState(VK_LBUTTON)`.

**Regras do controller:**
- **Idle:** quando o cursor entra na zona (`CursorOnPetTaskbar` e distância até o pet ≤ `TriggerRadius`), sorteia `random() < Chance` **uma vez por entrada**. A zona precisa ser deixada antes de sortear de novo.
- **Ao ganhar o sorteio**, vai para `Stealing`. A cada frame devolve um alvo que puxa o cursor em direção ao pet (lerp de 25% por frame) com um leve balanço horizontal. Ele guarda o último alvo devolvido.
- **Em Stealing, solta** (vai para `Cooldown` e devolve `null`) quando acontecer qualquer um destes:
  - o tempo passou de `DurationSeconds`;
  - `UserClicked`;
  - `Blocked`;
  - a distância entre o cursor real e o último alvo é maior que `ReleaseDistancePx`, ou seja, o usuário brigou.
- **Cooldown:** dura `CooldownSeconds`; depois volta para `Idle`.

**Passos:**
- [ ] Escrever os testes. O `random` deve ser fixo: `() => 0.0` sempre ganha e `() => 0.99` nunca ganha.
  - `Disabled_NeverSteals`;
  - `CursorEntersZone_WinsRoll_StartsStealing`;
  - `RollOncePerEntry`: com `random = 0.99` e o cursor parado na zona por 100 frames, `random` é chamado 1 vez;
  - `UserFightsBack_ReleasesAndCoolsDown`;
  - `Click_Releases`;
  - `Blocked_ReleasesImmediately`;
  - `Duration_Expires`;
  - `Cooldown_ThenIdleAgain`;
  - `CursorOnOtherTaskbar_NeverTriggers`.
- [ ] Rodar e ver falhar: `dotnet test tests/Pokebar.Tests --filter MouseStealControllerTests`. O esperado é erro de compilação ou FAIL.
- [ ] Implementar `MischiefConfig`, `MouseStealController` e `CursorInterop` (P/Invoke de `GetCursorPos`, `SetCursorPos` e `GetAsyncKeyState`).
- [ ] Rodar e ver passar, depois rodar o build da solução.
- [ ] Commit `feat: travessura de roubar o mouse (logica e config)`.

### Task 2: carregar cópia de botão da barra (lógica e captura)

**Arquivos:**
- Criar:
  - `Pokebar.DesktopPet/Mischief/TaskbarCarryController.cs`;
  - `Pokebar.DesktopPet/Mischief/TaskbarButtonLocator.cs`.
- Modificar: `Pokebar.DesktopPet/Pokebar.DesktopPet.csproj`, só se precisar de referência a `UIAutomationClient`/`UIAutomationTypes`. Com `UseWPF` elas já costumam estar disponíveis.
- Teste: `tests/Pokebar.Tests/TaskbarCarryControllerTests.cs`.

**Interfaces:**
- **Consome** o `MischiefConfig` da Task 1, com `TaskbarCarryDistancePx` e `TaskbarCarryWalkSpeed`. Se a Task 1 ainda não estiver na sua base, crie no seu branch só um stub idêntico do record com os campos e padrões da tabela; o merge reconcilia.
- **Produz** `readonly record struct TaskbarButtonInfo(string Name, int Left, int Top, int Width, int Height)`.
- **Produz** `sealed class TaskbarButtonLocator`:
  - `Task<IReadOnlyList<TaskbarButtonInfo>> GetButtonsAsync(IntPtr taskbarHandle)`: usa UI Automation em `Task.Run`, cacheia por 30 s e devolve lista vazia em qualquer erro;
  - `static BitmapSource? Capture(TaskbarButtonInfo b)`: usa `Graphics.CopyFromScreen` ou `BitBlt` e devolve o bitmap congelado com `Freeze()`.
- **Produz** `sealed class TaskbarCarryController(MischiefConfig cfg)`:
  - `TaskbarCarryPhase Phase { get; }`, com o enum `TaskbarCarryPhase { Idle, WalkingToButton, Carrying, Returning }`;
  - `bool TryStart(double petX, TaskbarButtonInfo target, int direction)`;
  - `TaskbarCarryFrame Update(double dt, bool blocked)`;
  - `readonly record struct TaskbarCarryFrame(double? PetTargetX, double? OverlayX, bool ShowOverlay, bool Finished)`.

**Regras do controller:**
- **WalkingToButton:** o pet anda até o centro X do botão.
- **Carrying:** o overlay acompanha o pet por `TaskbarCarryDistancePx` na direção `direction`.
- **Returning:** o pet volta e o overlay volta junto até o X original do botão.
- **Fim:** `ShowOverlay=false` e `Finished=true`.
- **Bloqueio:** `blocked` em qualquer fase vai direto para o fim, com `ShowOverlay=false`.

**Passos:**
- [ ] Escrever os testes:
  - `TryStart_GoesToWalkingToButton`;
  - `FullCycle_EndsAtOriginalXAndHidesOverlay`;
  - `CarryDistance_RespectsConfig`;
  - `Blocked_EndsImmediatelyAndHides`;
  - `TryStart_WhileBusy_ReturnsFalse`.
- [ ] Rodar e ver falhar.
- [ ] Implementar o controller e o locator. No locator:
  - percorra a árvore UIA a partir do handle da barra (`Shell_TrayWnd` ou `Shell_SecondaryTrayWnd`);
  - pegue os elementos com `ControlType.Button` cujo retângulo fica dentro da barra, ignorando a bandeja e o relógio;
  - no Windows 11 as classes são `Taskbar.TaskListButtonAutomationPeer`, então não dependa do nome da classe, filtre por retângulo e tipo.
- [ ] Rodar os testes e o build.
- [ ] Commit `feat: travessura de carregar copia de botao da barra (logica)`.

### Task 3: ligar no jogo e nas configurações (depois da Task D do RAIO-X)

**Arquivos:**
- `Pokebar.DesktopPet/MainWindow.xaml.cs`;
- `Pokebar.DesktopPet/SettingsWindow.xaml.cs`, e o `.xaml` se for o padrão da aba;
- `Pokebar.DesktopPet/locale/pt-BR.json`, `en-US.json` e os demais `locale/*.json` existentes.

**Interfaces:**
- **Consome:** `MouseStealController`, `CursorInterop`, `TaskbarCarryController`, `TaskbarButtonLocator`, a `IconOverlayWindow` (`ShowAt` e `HideOverlay`), o `FullscreenService` e a `TaskbarService.TaskbarInfo` atual do pet.

**Passos:**
- [ ] **No game loop**, perto de onde `_desktopIconService.Update` roda, por volta das linhas 2095–2135:
  - monte o `Blocked` com a mesma regra dos ícones, mais `_isDragging`, `_gravityActive`, `_combatManager.IsActive` e captura ativa;
  - roubo: `CursorInterop.TryGetCursorPos`, `CursorOnPetTaskbar` (cursor dentro do retângulo da `_currentTaskbar`) e `UserClicked = CursorInterop.IsLeftButtonDown()`; se `Update` devolver um ponto, chame `SetCursorPos`;
  - carregar: quando o pet estiver ocioso e passar no sorteio de `TaskbarCarryFrequency`, peça os botões com `GetButtonsAsync`, escolha um aleatório, chame `Capture` e depois `TryStart`;
  - a cada frame, aplique `PetTargetX` ao pet (andar até o X) e `OverlayX` com `_iconOverlay.ShowAt`, ou `HideOverlay`.
- [ ] **Fechar e pausar:** em `OnClosed`/`OnClosing` e quando pausar, cancele as duas travessuras e esconda o overlay.
- [ ] **Configurações:** grupo "Travessuras" na aba de comportamento, com:
  - checkbox "Roubar o mouse na barra";
  - checkbox "Carregar ícones da barra (só visual)";
  - combo de frequência.
  Salve em `_config.Mischief`, seguindo o padrão de `DesktopIcons`, por volta das linhas 170 e 610.
- [ ] **Textos:** chaves `settings.mischief.title`, `settings.mischief.mouse_steal`, `settings.mischief.taskbar_carry` e `settings.mischief.frequency` em todos os `locale/*.json`.
- [ ] **Verificação:** build com 0 erros e os testes passando.
- [ ] **Commit:** `feat: travessuras ligaveis nas configuracoes`.

### Task 4: teste prático (controlador)
- [ ] Use a skill `testar-app-desktop` com a cópia em `D:\Projetos\pokebar-teste`. Ligue as duas opções num config de teste, com o backup do `%APPDATA%\Pokebar` feito antes.
- [ ] **Verificar** os cinco Pontos de atenção na revisão; o 1 e o 4 são os principais.
- [ ] **Registrar:** confira pelo log e pelas capturas que a barra real ficou igual (print antes e depois).
