# Raio-x do PokeBar2 — 19/12/2026

Base analisada: `tocanu/PokeBar2`, branch `master`, commit `8f55c0a`.
Método: compilação com analisadores do .NET, execução dos testes e leitura do código de MainWindow, save/config, combate, sprites, auto-update, instalador, ícones da área de trabalho e quests.

Legenda de confiança:
- **Confirmado:** comprovado compilando ou rodando, ou o código não deixa outra leitura.
- **Provável:** o caminho no código existe, mas ainda não foi reproduzido com o app rodando.

---

## 1. Críticos

### 1.1 A branch `master` não compila — Confirmado
O commit `153e113` adicionou `Pokebar.Core/Serialization/GameplayConfigMigrations.cs`, que usa `GameplayConfig.ConfigVersion`. Essa propriedade não existe no `GameplayConfig.cs` commitado. Resultado: 6 erros de compilação (CS1061/CS0117).
- Atualização: a cópia local em `D:\Projetos\PokeBar2` já tem o `ConfigVersion` e chama o `Migrate` no `GameplayConfigLoader`, mas isso não foi commitado (18 arquivos alterados). Falta commitar e dar push.

### 1.2 Sem proteção contra duas instâncias — Confirmado
Não há Mutex nem qualquer checagem de instância única. Cenários comuns:
- autostart abre uma instância e o usuário clica no atalho;
- o instalador abre o app no fim (`postinstall`) enquanto o autostart também abre.

Com duas instâncias, aparecem dois pets e dois ícones na bandeja, e os dois processos gravam o mesmo `save.json` a cada 60 s e a cada evento. Ganha quem salvar por último, e o progresso do outro se perde.

### 1.3 Um erro no loop do jogo vira uma enxurrada de janelas de erro — Provável (alto impacto)
`App.OnDispatcherUnhandledException` mostra um `MessageBox` e marca `Handled = true`. Se qualquer exceção acontecer dentro de `OnCompositionTargetRendering`, que roda a cada frame, ela se repete no frame seguinte. Como o `MessageBox` é modal e o loop de renderização continua rodando dentro dele, abre uma janela de erro por frame, empilhadas. Na prática, qualquer bug pequeno no loop trava o PC do usuário.
Correção: depois de N erros seguidos, desligar o loop, registrar no log e mostrar uma única mensagem.

### 1.4 Evolução não funciona na versão instalada — Confirmado
- `evolution_data.json` e `gameplay_default.json` existem em `Assets/`, mas o `.csproj` só copia `pokemon_offsets_runtime.json` para a saída. O `dotnet publish` não inclui esses dois arquivos, então o instalador também não.
- `ResolveAssetPath` nem procura em `AppContext.BaseDirectory\Assets`. Ele só procura caminhos de desenvolvimento e `Assets\` relativo à pasta atual, que no autostart costuma ser outra.
- Efeito: no app instalado, `_evolutionService` fica vazio. Evolução por nível, amizade e pedra nunca acontece, e o menu de pedras fica vazio. A config padrão que vem junto também nunca é usada.
- Na sua máquina de desenvolvimento funciona, e por isso o problema passa despercebido.

### 1.5 Config corrompida ou incompatível volta ao padrão em silêncio e é sobrescrita — Confirmado
- `GameplayConfigLoader.Load` devolve `new GameplayConfig()` em qualquer erro, sem backup. Na próxima vez que as configurações forem salvas, o arquivo do usuário é substituído pelos padrões.
- `GameplayConfigLoader.Save` e `ProfileManager.SaveSettings` usam `File.WriteAllText` direto, sem arquivo temporário. Se o app cair durante a gravação, o arquivo fica corrompido e na abertura seguinte tudo volta ao padrão.
- No save do jogo é parecido: se o `save.json` e o backup falharem ao desserializar, por exemplo por mudança de formato numa atualização, o app começa um jogo novo e o autosave de 60 s sobrescreve o arquivo antigo. Antes de começar do zero, o arquivo ilegível deveria ser guardado como `save.corrupt-<data>.json`.

---

## 2. Bugs de gameplay

### 2.1 Combate congela se "Bloquear spawns" for ativado durante a luta — Confirmado
Em `MainWindow.xaml.cs:1103`, `_combatManager.Update` só roda quando `!_blockSpawns`. Se a opção for ativada no meio de uma luta, o combate nunca termina: o pet fica em `Fighting`, `UpdateTaskbarTravel` e `UpdateMoodAndBehavior` saem cedo, e o pet fica parado até a opção ser desativada. Bloquear spawns deveria impedir lutas novas, não pausar a que já está em andamento.

### 2.2 Dailies resetam às 21h no Brasil — Confirmado
`QuestService` usa `DateTime.UtcNow.Date` para "hoje". Em UTC-3 o dia vira às 21:00. O streak e a geração das dailies seguem o mesmo horário.

### 2.3 Inimigos usam limites diferentes depois de trocar de monitor — Confirmado (inconsistência)
Em `UpdateEnemyMovement`, linhas 1630–1631, os limites são recalculados com `taskbar.BoundsPx.Left/Right`. Em todo o resto do código (pet e o próprio inimigo antes da troca) são usados `TravelLeft/TravelRight`, que vieram com o commit "MonitorBoundsPx". Faltou migrar esse ponto, o mesmo tipo de bug que gerou os vários fixes de limite de monitor.

### 2.4 "Restaurar layout" dos ícones não volta ao layout original — Confirmado (modo "real")
`DesktopIconService.Initialize` grava o layout atual em disco toda vez que roda, ou seja, a cada abertura do app e a cada vez que as configurações são salvas, porque `ApplyConfigChanges` recria o serviço. Os ícones que o pet já tinha arrastado passam a contar como "originais". Depois de reiniciar, o arranjo verdadeiro do usuário se perde.
Além disso, se o app for fechado à força ou morrer durante o "carrying", o ícone fica onde parou. O modo é opt-in (o padrão é "off"), o que reduz o alcance do problema.

### 2.5 Arrastar o pet passando para outro monitor — Provável
Durante o arrasto, `UpdateTaskbarTravel` continua rodando a cada frame. Ele pode prender o pet na borda (`ClampToTaskbar`) ou chamar `SetCurrentTaskbar`, que reposiciona Y no chão, enquanto o mouse ainda segura o pet. A gravidade cai até o Y do monitor de origem.

### 2.6 Pop-up de evolução abre dentro do loop do jogo — Provável
`LevelUp` dispara `CheckEvolution` e abre um `MessageBox`, chamado de dentro do frame (`UpdateMoodAndBehavior` → `OnWalkTime`). O loop continua rodando por baixo do diálogo e reentra no meio do frame anterior. Quando o diálogo fecha, o resto do frame original continua com estado antigo.

---

## 3. Desempenho e memória (o app fica ligado o dia inteiro)

### 3.1 O cache de bitmaps nunca é limpo — Confirmado
`SpriteLoader._bitmapCache` guarda cada spritesheet PNG carregado. O LRU do `SpriteCache` descarta os conjuntos de animação, mas as folhas continuam em `_bitmapCache`, e `ClearBitmapCache()` não é chamado em lugar nenhum. Cada espécie que aparece adiciona cerca de 12 folhas que ficam na memória para sempre, então o consumo de RAM só cresce ao longo do dia.

### 3.2 Corrida de threads no carregamento de sprites — Provável
`SpriteCache.GetAnimationsAsync` usa `Task.Run` para carregar sprites, e isso escreve em `SpriteLoader._bitmapCache`, um `Dictionary` sem lock. Ao mesmo tempo a thread de UI faz `GetAnimations` síncrono (Pokédex, PC Box, Settings, troca de pokémon). Escrita concorrente em `Dictionary` pode corromper a estrutura: exceção, loop infinito ou sprite errado. É o tipo de bug "às vezes o inimigo fica invisível".

### 3.3 Loop de 60 Hz mesmo parado
- `CompositionTarget.Rendering` acorda a UI em toda renderização. O "throttle" só pula a lógica, a CPU e a GPU continuam ativas.
- `WindowHelper.EnsureTopmost` chama `SetWindowPos(HWND_TOPMOST, SWP_SHOWWINDOW)` em todo tick, até com o app pausado ou o pet invisível. São chamadas entre processos dezenas de vezes por segundo, e o pet briga pela posição no topo com outras janelas "sempre no topo".
- `IsTaskbarHidden`, que faz duas chamadas Win32, roda por frame para o pet e para cada inimigo.
- Para um pet, um `DispatcherTimer` de 30 fps quando ativo e de 5 fps quando ocioso resolveria.

### 3.4 Um registro novo alocado por frame
As estatísticas `TotalDistanceWalked` e `TotalPlayTimeSeconds` recriam `SaveData` e `PlayerStats` com `with` a cada frame. Isso gera lixo para o GC o tempo todo. Bastaria um contador simples, copiado para o save só na hora de salvar.

### 3.5 Serviço de ícones recriado sem descartar o anterior
`ApplyConfigChanges` cria um `DesktopIconService` novo a cada vez que as configurações são salvas, sem cancelar as assinaturas de eventos do antigo.

---

## 4. Auto-update

- **Sem checagem de integridade:** não há verificação de hash nem de assinatura do instalador baixado. Qualquer asset `.exe` da release é aceito.
- **Cache inseguro:** um arquivo `PokeBar-Setup-x.exe` já existente em `%TEMP%` com o mesmo tamanho é reutilizado sem conferência. O download também é escrito direto no nome final, sem `.partial`.
- **Menor:** a mensagem "Baixando..." no tooltip não volta ao texto normal quando o download é cancelado.

Sugestão: publicar o SHA-256 no corpo da release e conferir antes de executar, ou assinar o instalador.

---

## 5. Dívida estrutural (a causa de "sempre aparece mais um bug")

| Sinal | Valor |
|---|---|
| `MainWindow.xaml.cs` | 3.240 linhas, 96 métodos, cria 14 serviços com `new` |
| Testes | 6 testes (156 linhas) para cerca de 18 mil linhas; nenhum cobre combate, captura, nível, quests, save ou evolução |
| Commits recentes | 15 dos últimos 27 são "fix" |
| Bindings no XAML | Quase nenhum; a lógica fica no code-behind |
| `PerformSave` | Copia cerca de 25 campos à mão. Um campo novo em `SaveData` esquecido ali é zerado a cada save, sem aviso |
| Textos | Mistura de `Localizer`, português fixo no código ("Pokébola recarregada!", "Sandbox ativado") e inglês fixo ("Ooh!", "Desktop Icons", "Auto-arrange detected!") |
| Hotkey de debug | `Ctrl+Shift+Y` força um shiny e vai junto na versão de release |
| `catch {}` vazios | 24 |

**Por que os bugs voltam:** todo estado do jogo (posição, combate, captura, drag, gravidade, falas, ícones, quests, save) mora em campos do `MainWindow` e é alterado por dezenas de métodos dentro do mesmo frame. Uma correção num fluxo (por exemplo, os limites do monitor) precisa ser repetida em 4 ou 5 lugares, e um deles sempre fica para trás, como o bug 2.3. Sem testes, ninguém percebe.

---

## 6. Plano recomendado

1. **Hoje, rápido:**
   - commitar o `ConfigVersion` que falta e ligar o `Migrate`;
   - adicionar Mutex de instância única;
   - incluir `evolution_data.json` e `gameplay_default.json` no `.csproj` e procurar `BaseDirectory\Assets`;
   - corrigir o combate travado (2.1) e a data local das dailies (2.2);
   - colocar um limite no handler de exceções do loop (1.3).
2. **Proteger os dados:** gravar config e settings de forma atômica (`tmp` + `Move`) e guardar arquivos corrompidos em vez de apagá-los.
3. **Rede de segurança:** testes de caracterização para `CombatManager.SimulateRounds` (com `Random` com seed), `QuestService` (datas), `LevelService`, `EvolutionService`, `SaveManager` (ida e volta e arquivo corrompido) e `TypeChart`.
4. **Desmontar o MainWindow** em etapas, com os testes rodando a cada passo:
   - extrair `GameLoop` (tick, ordem dos updates);
   - extrair `MonitorTravel` (taskbars, limites, fullscreen), unificando os 4 trechos de clamp;
   - extrair `EnemyDirector` (spawn, janelas, limpeza);
   - extrair `PlayerInteraction` (drag, gravidade, carinho, chase);
   - extrair `SaveCoordinator` (substitui o `PerformSave` manual).
5. **Desempenho:** limite no cache de bitmaps com lock, troca do `CompositionTarget` por um timer e chamada do `EnsureTopmost` só quando necessário.
6. **Acabamento:** textos todos no `Localizer`, hotkey de debug só em Debug e evolução com uma janela própria no tema FireRed em vez de `MessageBox`.

Cada item com "Provável" deve ser reproduzido primeiro com a skill `testar-app-desktop`, para confirmar e depois provar a correção.
