using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.GamesService.Interfaces;
using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace JASM.ModManager.WinUI.Services.ModHandling;

/// <summary>
/// 角色皮肤服务：判断模组属于哪个游戏内皮肤，并按皮肤对模组分组。
/// </summary>
public class CharacterSkinService
{
    private readonly ILogger<CharacterSkinService> _logger;
    private readonly ModCrawlerService _modCrawlerService;
    private readonly ISkinManagerService _skinManagerService;
    private readonly IGameService _gameService;

    /// <summary>创建角色皮肤服务。</summary>
    /// <param name="modCrawlerService">用于扫描模组目录并识别皮肤的服务。</param>
    /// <param name="skinManagerService">模组管理服务。</param>
    /// <param name="gameService">游戏信息服务。</param>
    /// <param name="logger">日志记录器。</param>
    public CharacterSkinService(ModCrawlerService modCrawlerService, ISkinManagerService skinManagerService,
        IGameService gameService, ILogger<CharacterSkinService> logger)
    {
        _modCrawlerService = modCrawlerService;
        _skinManagerService = skinManagerService;
        _gameService = gameService;
        _logger = logger;
    }

    /// <summary>筛选出属于指定皮肤（或无法识别但需保留）的模组。</summary>
    /// <param name="skin">目标游戏内皮肤。</param>
    /// <param name="mods">待筛选的模组集合。</param>
    /// <param name="useSettingsCache">读取模组设置时是否使用缓存。</param>
    /// <param name="ignoreUndetectableMods">是否忽略无法识别皮肤的模组。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async IAsyncEnumerable<ISkinMod> FilterModsToSkinAsync(ICharacterSkin skin,
        IEnumerable<ISkinMod> mods, bool useSettingsCache = false, bool ignoreUndetectableMods = false,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        foreach (var mod in mods)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var modSettings = await mod.Settings.TryReadSettingsAsync(useCache: useSettingsCache, cancellationToken: cancellationToken);

            if (modSettings is null)
            {
                _logger.LogWarning("Could not read settings for mod {mod}", mod.Name);
                Debugger.Break();

                if (ignoreUndetectableMods)
                    continue;
            }


            var modSkin = modSettings?.CharacterSkinOverride;

            // 有皮肤覆盖，且与当前展示的皮肤匹配
            if (modSkin is not null && skin.InternalNameEquals(modSkin))
            {
                yield return mod;
                continue;
            }

            // 有覆盖皮肤，但与角色的任何皮肤都不匹配
            if (modSkin is not null && !skin.Character.Skins.Any(skinVm =>
                    skinVm.InternalNameEquals(modSkin)))
            {
                // 这种情况下，覆盖皮肤不是该角色的有效皮肤，因此直接添加。
                yield return mod;
                continue;
            }

            ICharacterSkin? detectedSkin;
            try
            {
                detectedSkin =
                    _modCrawlerService.GetFirstSubSkinRecursive(mod.FullPath, skin.Character.InternalName,
                        cancellationToken);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }


            // 如果能检测到皮肤，且模组没有覆盖皮肤，则检查检测到的皮肤是否与当前展示的皮肤匹配。
            // 无手动覆盖时，根据目录结构自动识别的皮肤进行匹配
            if (modSkin is null && detectedSkin is not null && detectedSkin.InternalNameEquals(skin.InternalName))
            {
                yield return mod;
                continue;
            }

            // 如果无法检测到皮肤，且模组没有覆盖皮肤。
            // 若调用方希望看到无法检测的模组，则将其添加。
            if (detectedSkin is null && modSkin is null && !ignoreUndetectableMods)
                yield return mod;
        }
    }


    /// <summary>获取指定角色皮肤对应的模组。</summary>
    /// <param name="skin">目标游戏内皮肤。</param>
    /// <param name="ignoreUndetectableMods">是否忽略无法识别皮肤的模组。</param>
    public async IAsyncEnumerable<ISkinMod> GetModsForSkinAsync(ICharacterSkin skin,
        bool ignoreUndetectableMods = false)
    {
        var modList = _skinManagerService.GetCharacterModList(skin.Character);

        var mods = modList.Mods.Select(entry => entry.Mod).ToArray();
        await foreach (var skinMod in FilterModsToSkinAsync(skin, mods, ignoreUndetectableMods))
            yield return skinMod;
    }

    /// <summary>获取指定皮肤对应的模组条目（包含启用状态等列表信息）。</summary>
    /// <param name="skin">目标游戏内皮肤。</param>
    /// <param name="useSettingsCache">读取模组设置时是否使用缓存。</param>
    /// <param name="ignoreUndetectableMods">是否忽略无法识别皮肤的模组。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async IAsyncEnumerable<CharacterSkinEntry> GetCharacterSkinEntriesForSkinAsync(ICharacterSkin skin, bool useSettingsCache = false,
        bool ignoreUndetectableMods = false, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var modList = _skinManagerService.GetCharacterModList(skin.Character);

        var mods = modList.Mods.ToArray();
        await foreach (var skinMod in FilterModsToSkinAsync(skin, mods.Select(ske => ske.Mod),
                           ignoreUndetectableMods: ignoreUndetectableMods, useSettingsCache: useSettingsCache,
                           cancellationToken: cancellationToken).ConfigureAwait(false))
        {

            yield return mods.First(m => m.Id == skinMod.Id);
        }

    }


    /// <summary>获取指定角色下按皮肤分组的模组，并单独列出无法识别的模组。</summary>
    /// <param name="character">目标角色。</param>
    /// <returns>分组结果；角色没有模组列表时返回 <see langword="null"/>。</returns>
    public async Task<GetAllModsBySkinResult?> GetAllModsBySkinAsync(ICharacter character)
    {
        var modList = _skinManagerService.GetCharacterModListOrDefault(character.InternalName);
        if (modList is null)
            return null;

        var mods = modList.Mods.Select(entry => entry.Mod).ToArray();

        var result = new Dictionary<ICharacterSkin, List<ISkinMod>>();
        foreach (var skin in character.Skins)
        {
            var modsForSkin = new List<ISkinMod>();
            await foreach (var skinMod in FilterModsToSkinAsync(skin, mods))
            {
                modsForSkin.Add(skinMod);
            }

            result.Add(skin, modsForSkin.ToList());
        }

        var unknownMods = mods
            .Where(mod => !result.Values.SelectMany(detectedMods => detectedMods)
                .Contains(mod))
            .ToList();

        return new GetAllModsBySkinResult(result, unknownMods);
    }


    /// <summary>推断模组对应的第一个游戏内皮肤：优先使用手动覆盖，其次目录自动识别。</summary>
    /// <param name="mod">目标模组。</param>
    /// <param name="character">限定角色，可为空。</param>
    /// <returns>匹配的皮肤；无法确定时返回 <see langword="null"/>。</returns>
    public async Task<ICharacterSkin?> GetFirstSkinForModAsync(ISkinMod mod, ICharacter? character = null)
    {
        var modSettings = await mod.Settings.TryReadSettingsAsync();

        if (modSettings is null)
        {
            _logger.LogWarning("Could not read settings for mod {mod}", mod.Name);
            Debugger.Break();
        }

        var modSkin = modSettings?.CharacterSkinOverride;


        if (!modSkin.IsNullOrEmpty())
        {
            var foundSkin = character?.Skins.FirstOrDefault(skinVm =>
                skinVm.InternalNameEquals(modSkin));

            if (foundSkin != null)
                return foundSkin;


            var allSkins = _gameService.GetCharacters().SelectMany(characterVm => characterVm.Skins).ToArray();

            var skin = allSkins.FirstOrDefault(skinVm =>
                skinVm.InternalNameEquals(modSkin));

            if (skin is not null)
                return skin;
        }

        var detectedSkin =
            _modCrawlerService.GetFirstSubSkinRecursive(mod.FullPath, character?.InternalName.Id);

        return detectedSkin;
    }

    /// <summary>按皮肤分组后的模组结果。</summary>
    /// <param name="ModsBySkin">每个游戏内皮肤对应的模组列表。</param>
    /// <param name="UndetectableMods">无法识别所属皮肤的模组。</param>
    public record GetAllModsBySkinResult(
        Dictionary<ICharacterSkin, List<ISkinMod>> ModsBySkin,
        List<ISkinMod> UndetectableMods);
}