# Correções rápidas do raio-x — Plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Corrigir os itens 1.3, 1.4, 2.1 e 2.2 do `RAIO-X.md`. Os itens 1.1 e 1.2 já estão resolvidos no commit `6a215cb` (build e Mutex).

**Architecture:** Mudanças mínimas em cada ponto. A lógica nova que dá para testar sem WPF fica no `Pokebar.Core`. O projeto de testes passa a referenciar o `Pokebar.DesktopPet` para cobrir `CombatManager` e `QuestService`.

**Tech Stack:** .NET 8, WPF, xUnit 2.5.

**Spec:** `RAIO-X.md`, seções 1.3, 1.4, 2.1 e 2.2.

## Global Constraints

- Branch `fix/raio-x-criticos`. Um commit por task, com mensagem terminando em `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Não mudar comportamento fora do item da task (ponytail: a menor mudança que resolve).
- Comentários e logs em português, seguindo o padrão do arquivo editado.
- `dotnet build PokebarV2.sln` sem erros e `dotnet test tests/Pokebar.Tests` verde ao fim de cada task.

## Review Focus

1. **Combate travado:** com `blockSpawns` ligado e uma luta já ativa, a luta precisa terminar e disparar `BattleEnded`. Coberto na Task 1.
2. **Virada de dia:** quest gerada às 22:00 no horário local não pode ser regerada às 23:30 do mesmo dia, e deve ser regerada às 00:05 do dia seguinte. Coberto na Task 2.
3. **Save antigo com datas em UTC:** a primeira abertura depois da correção pode regerar as dailies uma vez, o que é aceitável. Não pode lançar exceção nem zerar o streak quando o último claim foi ontem.
4. **Enxurrada de erros:** um erro a cada frame não pode abrir mais de um diálogo. Coberto na Task 3.
5. **App instalado:** `evolution_data.json` precisa estar em `bin/.../Assets/` depois do build. Coberto na Task 4.

---

### Task 0: Projeto de testes enxerga o DesktopPet (executar antes das demais)

**Files:**
- Modify: `tests/Pokebar.Tests/Pokebar.Tests.csproj`

- [ ] **Passo 1:** Mudar `TargetFramework` para `net8.0-windows`, adicionar `<UseWPF>true</UseWPF>` e `<ProjectReference Include="..\..\Pokebar.DesktopPet\Pokebar.DesktopPet.csproj" />`.
- [ ] **Passo 2:** Rodar `dotnet test tests/Pokebar.Tests`. Esperado: os 6 testes existentes passam.
- [ ] **Passo 3:** Commit `test: projeto de testes referencia DesktopPet`.

### Task 1: Combate termina mesmo com spawns bloqueados (2.1)

**Files:**
- Modify: `Pokebar.DesktopPet/Combat/CombatManager.cs` (`Update`)
- Modify: `Pokebar.DesktopPet/MainWindow.xaml.cs`, laço em torno da linha 1103
- Test: `tests/Pokebar.Tests/CombatManagerTests.cs`

**Interfaces:**
- Produz: `public void Update(double deltaTime, PlayerPet player, IEnumerable<EnemyPet> enemies, bool allowNewFights = true)`

- [ ] **Passo 1:** Escrever o teste `Update_ActiveFight_ResolvesEvenWhenNewFightsBlocked`. Criar `new CombatManager(new CombatConfig())`, um `PlayerPet(25)` e um `EnemyPet(19, seed: 1)` em colisão. Chamar `Update(0.016, p, [e])` até `IsActive` virar true (se a colisão depender de hitbox de sprite, usar o método interno que iniciar a luta). Depois chamar `Update(dt, p, [e], allowNewFights: false)` em passos que somem mais que `RoundDurationSeconds * RoundsPerFight`. Asserts: `IsActive == false` e `BattleEnded` disparou exatamente 1 vez.
- [ ] **Passo 2:** Escrever o teste `Update_NewFightsBlocked_DoesNotStartFight`. Com a mesma colisão e `allowNewFights: false` desde o início, assert `IsActive == false`.
- [ ] **Passo 3:** Rodar os testes. Esperado: falha de compilação, porque o parâmetro ainda não existe.
- [ ] **Passo 4:** Implementar. Quando `_active == null && !allowNewFights`, retornar depois de decrementar o cooldown. No `MainWindow`, chamar `_combatManager.Update(deltaTime, _pokemon, _entityManager.Enemies, allowNewFights: !_blockSpawns)` fora do `if (!_blockSpawns)`; só o `UpdateSpawn` continua dentro dele.
- [ ] **Passo 5:** Rodar os testes. Esperado: passam.
- [ ] **Passo 6:** Commit `fix: combate ativo termina mesmo com spawns bloqueados`.

### Task 2: Dailies viram o dia no horário local (2.2)

**Files:**
- Modify: `Pokebar.DesktopPet/Services/QuestService.cs`
- Test: `tests/Pokebar.Tests/QuestServiceTests.cs`

**Interfaces:**
- Produz: `public QuestService(QuestConfig config, Func<DateTime>? clock = null)`. O padrão é `() => DateTime.Now`. Todo `DateTime.UtcNow` do arquivo passa a usar `_clock()`.

- [ ] **Passo 1:** Escrever o teste `CheckDailyReset_SameLocalDayLateEvening_DoesNotRegenerate`. Relógio em 2026-12-19 10:00 local, chamar `EnsureInitialQuests()` e guardar `DailyQuestIds`. Avançar o relógio para 2026-12-19 22:30 e chamar `CheckDailyReset()`. Assert: `DailyQuestIds` igual ao guardado.
- [ ] **Passo 2:** Escrever o teste `CheckDailyReset_NextLocalDay_Regenerates`. Relógio em 2026-12-20 00:05. Assert: `LastDailyGeneratedDate.Value.Date == new DateTime(2026,12,20)`.
- [ ] **Passo 3:** Escrever o teste `CheckDailyReset_ClaimedYesterday_KeepsStreak`. Fazer `RestoreFromSave` com `DailyStreak = 3`, `LastDailyDate = 2026-12-19 21:00`, `LastDailyGeneratedDate = 2026-12-19 08:00`. Relógio em 2026-12-20 09:00. Assert: `DailyStreak == 3`.
- [ ] **Passo 4:** Rodar os testes. Esperado: falha de compilação (o construtor ainda não aceita `clock`).
- [ ] **Passo 5:** Implementar a injeção do relógio.
- [ ] **Passo 6:** Rodar os testes. Esperado: passam.
- [ ] **Passo 7:** Commit `fix: daily quests usam data local em vez de UTC`.

### Task 3: Proteção contra enxurrada de exceções (1.3)

**Files:**
- Create: `Pokebar.Core/Diagnostics/ExceptionStormGuard.cs`
- Modify: `Pokebar.DesktopPet/App.xaml.cs` (`OnDispatcherUnhandledException`)
- Test: `tests/Pokebar.Tests/ExceptionStormGuardTests.cs`

**Interfaces:**
- Produz: `public enum StormVerdict { ShowDialog, Suppress, Shutdown }`, `public sealed class ExceptionStormGuard(int maxErrors = 5, TimeSpan? window = null)`, com janela padrão de 10 s, e os métodos `StormVerdict Record(DateTime now)` e `void DialogClosed()`.
- Regras:
  - `ShowDialog` só quando nenhum diálogo está aberto e o total de erros na janela é menor que `maxErrors`.
  - `Suppress` quando há diálogo aberto.
  - `Shutdown` quando o total de erros dentro da janela chega a `maxErrors`.

- [ ] **Passo 1:** Escrever os testes:
  - `FirstError_ShowsDialog`;
  - `SecondErrorWhileDialogOpen_Suppressed`;
  - `FiveErrorsWithinTenSeconds_Shutdown`;
  - `ErrorsSpreadOverMinutes_NeverShutdown`, com um erro a cada 30 s, 10 vezes, chamando `DialogClosed()` entre eles: nunca retorna `Shutdown`.
- [ ] **Passo 2:** Rodar os testes. Esperado: falha de compilação.
- [ ] **Passo 3:** Implementar o guard. No `App`, em `Suppress`, só logar e marcar `Handled = true`. Em `ShowDialog`, mostrar o diálogo atual e chamar `DialogClosed()` em `finally`. Em `Shutdown`, logar como Fatal, mostrar um único `MessageBox` com `error.fatal.*` e chamar `Shutdown(1)`; o save acontece no `MainWindow.OnClosed`.
- [ ] **Passo 4:** Rodar os testes. Esperado: passam.
- [ ] **Passo 5:** Commit `fix: limita dialogos de erro e encerra em loop de excecoes`.

### Task 4: Assets de evolução e config padrão vão no build (1.4)

**Files:**
- Modify: `Pokebar.DesktopPet/Pokebar.DesktopPet.csproj`
- Modify: `Pokebar.DesktopPet/MainWindow.xaml.cs` (`ResolveAssetPath`, por volta da linha 3157)

- [ ] **Passo 1:** No csproj, adicionar `..\Assets\evolution_data.json` e `..\Assets\gameplay_default.json` como `<None Include>`, com `<Link>Assets\<nome></Link>` e `CopyToOutputDirectory=PreserveNewest`, seguindo o bloco do `pokemon_offsets_runtime.json`.
- [ ] **Passo 2:** Em `ResolveAssetPath`, colocar `Path.Combine(baseDir, "Assets", filename)` como primeiro candidato.
- [ ] **Passo 3:** Rodar `dotnet build PokebarV2.sln`. Depois rodar `ls Pokebar.DesktopPet/bin/Debug/net8.0-windows/Assets/`. Esperado: `evolution_data.json`, `gameplay_default.json` e `Final/`.
- [ ] **Passo 4:** Commit `fix: incluir evolution_data e gameplay_default no build/instalador`.

---

**Execução:** a Task 0 roda primeiro, aqui na sessão. Depois as Tasks 1+4 (agente A, as duas mexem no `MainWindow`), a Task 2 (agente B) e a Task 3 (agente C) rodam em paralelo, cada agente em um git worktree próprio, porque builds paralelos na mesma pasta travam a pasta `obj`. No fim, merge das 3 branches em `fix/raio-x-criticos`, build, testes e revisão.
