# RAIO-X parte 2: plano de implementação

> **Para agentes:** use superpowers:subagent-driven-development. Cada Task roda num worktree próprio e as quatro rodam em paralelo, porque nenhuma toca arquivos de outra.

**Objetivo:** corrigir os itens restantes do `RAIO-X.md`: 1.5, 2.3–2.6, 3.1–3.5 e 4.
**Arquitetura:** correções pontuais, sem refatorar o `MainWindow`. Cada mudança testável ganha teste xUnit em `tests/Pokebar.Tests`.
**Stack:** C# .NET 8, WPF, xUnit.
**Spec:** `RAIO-X.md`, seções 1.5, 2.3–2.6, 3 e 4.

## Restrições globais
- Base: branch `fix/raio-x-parte2`, commit 3831a78 ou posterior.
- Antes de compilar no worktree, copie `D:\Projetos\PokeBar2\Assets\Final\*.json` para `Assets\Final\` do worktree. Esses arquivos estão no gitignore e não devem ser commitados.
- `dotnet build PokebarV2.sln` tem que terminar com 0 erros, e `dotnet test tests/Pokebar.Tests` tem que passar 100%.
- Não mude nada fora dos arquivos listados na sua Task.
- Commits em português, no formato `fix: ...`, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Nenhum subagente pode criar outros subagentes.

## Pontos de atenção na revisão
- Um save ou config ilegível nunca pode ser sobrescrito sem uma cópia `*.corrupt-<data>.json` ao lado.
- Uma gravação interrompida no meio nunca pode deixar o arquivo final truncado: grave num temporário e troque de lugar.
- O cache de sprites não pode crescer sem limite durante o dia, e o acesso a ele precisa ser seguro entre threads.
- Um instalador com hash diferente do publicado nunca pode ser executado.
- Pausado ou invisível, o pet não deve chamar `SetWindowPos` a cada frame.

---

### Task A: gravação segura de config, settings e save (1.5)
**Arquivos:**
- Pokebar.Core/Serialization/GameplayConfigLoader.cs, ProfileManager.cs, SaveManager.cs;
- novo Pokebar.Core/Serialization/SafeFile.cs;
- teste em tests/Pokebar.Tests/SafeFileTests.cs.

**Produz:**
- `public static class SafeFile`;
- `void WriteAllTextAtomic(string path, string text)`: grava `path + ".tmp"` e usa `File.Move(tmp, path, overwrite: true)`, ou `File.Replace` quando o destino existir;
- `string? QuarantineCorrupt(string path, DateTime now)`: copia o arquivo para `<nome>.corrupt-yyyyMMdd-HHmmss<ext>` e devolve o caminho, ou null se o arquivo não existir.

**Passos:**
1. Escreva os testes primeiro:
   - `WriteAllTextAtomic_CreatesAndOverwrites`;
   - `WriteAllTextAtomic_LeavesNoTmp`;
   - `QuarantineCorrupt_CopiesWithTimestampName`;
   - `QuarantineCorrupt_MissingFile_ReturnsNull`.
2. Rode os testes e confira que falham.
3. Implemente `SafeFile`.
4. Troque as gravações:
   - `GameplayConfigLoader.Save` e `ProfileManager.SaveSettings` passam a usar `WriteAllTextAtomic`;
   - no `SaveManager`, use o helper no lugar do tmp manual.
5. Proteja os arquivos ilegíveis:
   - em `GameplayConfigLoader.Load`, quando o arquivo existir mas falhar ao desserializar, chame `QuarantineCorrupt` antes de devolver o padrão e registre um `Log.Warning`;
   - faça o mesmo no `SaveManager` quando o save e o backup falharem;
   - faça o mesmo no carregamento de settings do `ProfileManager`.
6. Teste de integração: `GameplayConfigLoader_CorruptFile_IsQuarantined`. Se `Load` só aceitar caminho fixo, use um overload com caminho.
7. Rode os testes e o build, e faça o commit.

### Task B: cache de sprites com limite e seguro entre threads (3.1, 3.2)
**Arquivos:** Pokebar.DesktopPet/Animation/SpriteLoader.cs e SpriteCache.cs, teste em tests/Pokebar.Tests/SpriteLoaderCacheTests.cs.

**Passos:**
1. Proteja todo acesso a `_bitmapCache`, e a qualquer outro dicionário compartilhado do `SpriteLoader`, com `lock`. Na leitura, use double-check: tente ler, carregue fora do lock e grave dentro dele. Também vale `ConcurrentDictionary`.
2. Ao descartar um dex por LRU, o `SpriteCache` chama `_loader.EvictDex(int dex)`, um método novo que remove as folhas desse dex do `_bitmapCache`. As chaves precisam permitir achar o dex; se não permitirem, guarde um índice dex → chaves.
3. Bitmaps WPF congelados (`Freeze`) podem ser compartilhados entre threads. Garanta que todo bitmap no cache esteja congelado.
4. Teste: `EvictDex_RemovesOnlyThatDex`. Use um método `internal` para contar entradas e um seam de carga se precisar. `InternalsVisibleTo("Pokebar.Tests")` já existe.
5. Rode os testes e o build, e faça o commit.

### Task C: atualização automática com integridade (4)
**Arquivos:** Pokebar.DesktopPet/Services/UpdateService.cs, installer/build-release.ps1, teste em tests/Pokebar.Tests/UpdateIntegrityTests.cs.

**Passos:**
1. Download:
   - baixe sempre para `<final>.partial` e renomeie só depois de concluir e verificar;
   - nunca reutilize um instalador já existente em `%TEMP%` só porque o tamanho bate. Apague e baixe de novo, ou reutilize apenas se o SHA-256 bater.
2. Hash publicado:
   - procure um asset `<nomeDoInstalador>.sha256` na release, com o hex na primeira palavra;
   - se não houver, procure no corpo da release uma linha `SHA256: <hex>` ou `<hex>  <nomeDoInstalador>`.
3. Verificação:
   - se o hash existir e não bater, apague o arquivo, registre `Log.Error` e não execute;
   - se a release não publicar hash, registre `Log.Warning` e continue. Assim as releases antigas não quebram.
4. Coloque o parse e a comparação numa classe estática pura e testável, `UpdateIntegrity`, em UpdateService.cs ou em arquivo próprio na mesma pasta:
   - `string? ParseSha256(string? releaseBody, string? sha256AssetText, string installerName)`;
   - `bool Matches(string filePath, string expectedHex)`.
5. Tooltip: quando o download for cancelado ou falhar, o texto "Baixando..." volta ao normal. Se isso morar em outro arquivo, mexa só nesse ponto.
6. No `installer/build-release.ps1`, depois de gerar o instalador, grave `<instalador>.sha256` com `Get-FileHash -Algorithm SHA256` e imprima a linha para colar no corpo da release.
7. Testes:
   - `ParseSha256_FromAsset`;
   - `ParseSha256_FromBodyLine`;
   - `ParseSha256_Missing_ReturnsNull`;
   - `Matches_TrueAndFalse`, usando um arquivo temporário.
8. Rode os testes e o build, e faça o commit.

### Task D: MainWindow e ícones (2.3, 2.4, 2.5, 2.6, 3.3, 3.4, 3.5)
**Arquivos:** Pokebar.DesktopPet/MainWindow.xaml.cs, Pokebar.DesktopPet/Services/DesktopIconService.cs e Pokebar.DesktopPet/Interop/WindowHelper.cs, se precisar.

**Passos:**
1. **2.3:** em `UpdateEnemyMovement`, por volta das linhas 1630–1631, troque `taskbar.BoundsPx.Left/Right` por `TravelLeft/TravelRight`, como no resto do código.
2. **2.5:** com `_isDragging` true, `UpdateTaskbarTravel` não pode prender o pet na borda nem trocar o monitor. Ao soltar, ache o monitor ou taskbar sob o X atual e use o Y do chão desse monitor como alvo da gravidade. Hoje o alvo é `_dragStartPokemonY`. Sem taskbar sob o ponto, use a mais próxima.
3. **2.6:** o `MessageBox` de evolução não pode abrir dentro do frame. Adie com `Dispatcher.BeginInvoke(..., DispatcherPriority.Background)`. Com um diálogo aberto, o loop não pode reentrar na lógica de evolução. Use uma flag `_evolutionPromptOpen`.
4. **3.3:**
   - `EnsureTopmost` roda no máximo uma vez por segundo, e nunca com o app pausado ou o pet invisível;
   - `IsTaskbarHidden` é cacheado por taskbar a cada 250 ms;
   - não troque o driver do loop (`CompositionTarget.Rendering`).
5. **3.4:**
   - `TotalDistanceWalked` e `TotalPlayTimeSeconds` acumulam em campos `double` simples;
   - os valores vão para o `SaveData`/`PlayerStats` só em `PerformSave` e onde as stats são lidas para exibir;
   - nenhum `with` por frame.
6. **3.5:** antes de recriar o `DesktopIconService` em `ApplyConfigChanges`, desassine os eventos do antigo e chame `Dispose`. Implemente `IDisposable` se não houver.
7. **2.4:**
   - `DesktopIconService.Initialize` só grava o layout "original" quando ainda não existe `desktop_icon_layout.json`;
   - a gravação acontece uma vez, e o arquivo passa a ser a referência;
   - se um ícone estiver sendo carregado, devolva-o à posição original no `Dispose` e no fechamento do app.
8. Teste: o que der para isolar sem WPF, como o throttle de tempo. Se nada for isolável, descreva no relatório a verificação manual.
9. Rode o build e os testes, e faça o commit. Pode ser um commit por item.
