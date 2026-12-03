using JASM.ModManager.Core.Contracts.Entities;
using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.Core.Entities.Mods.FileModels;

namespace JASM.ModManager.Core.Entities.Mods.SkinMod;

/// <summary>
/// 负责读取与写回模组合并 ini 中的按键切换（KeySwap）配置。
/// </summary>
public class SkinModKeySwapManager
{
    private readonly ISkinMod _skinMod;
    private List<KeySwapSection>? _keySwaps;

    /// <summary>
    /// 为指定模组创建按键切换管理器。
    /// </summary>
    public SkinModKeySwapManager(ISkinMod skinMod)
    {
        _skinMod = skinMod;
    }

    /// <summary>
    /// 清空已缓存的按键切换配置。
    /// </summary>
    public void ClearKeySwaps()
    {
        _keySwaps = null;
    }

    // 获取模组 ini 路径；没有可用 ini 时抛出异常。
    private async Task<string> GetIniPathAsync()
    {
        var iniPath = await _skinMod.GetModIniPathAsync().ConfigureAwait(false);
        if (iniPath is null)
            throw new InvalidOperationException("Mod ini could not be found");

        return iniPath;
    }

    /// <summary>
    /// 从模组 ini 中解析所有按键切换节，并缓存结果。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<IReadOnlyList<KeySwapSection>> ReadKeySwapConfiguration(
        CancellationToken cancellationToken = default)
    {
        List<string> keySwapLines = new();
        List<IniKeySwapSection> keySwaps = new();
        var keySwapBlockStarted = false;
        var currentLine = -1;
        var sectionLine = string.Empty;
        await foreach (var line in File.ReadLinesAsync(await GetIniPathAsync().ConfigureAwait(false), cancellationToken)
                           .ConfigureAwait(false))
        {
            currentLine++;
            // 跳过注释与空行。
            if (line.Trim().StartsWith(";") || string.IsNullOrWhiteSpace(line))
                continue;

            // 遇到新的节，或当前节行数异常偏多（> 9）时，结束并解析当前节。
            if (IniConfigHelpers.IsSection(line) && keySwapBlockStarted ||
                keySwapBlockStarted && keySwapLines.Count > 9)
            {
                keySwapBlockStarted = false;

                var keySwap = IniConfigHelpers.ParseKeySwap(keySwapLines, sectionLine);
                if (keySwap is not null)
                    keySwaps.Add(keySwap);
                keySwapLines.Clear();

                if (IniConfigHelpers.IsSection(line))
                {
                    sectionLine = line;
                    keySwapBlockStarted = true;
                }
                else
                {
                    sectionLine = string.Empty;
                }


                continue;
            }

            if (IniConfigHelpers.IsSection(line))
            {
                keySwapBlockStarted = true;
                sectionLine = line;
                continue;
            }

            // 防御性处理：节内行数超过 10 仍未结束，直接丢弃该节，避免无限累积。
            if (keySwapLines.Count > 10 && !IniConfigHelpers.IsSection(line) &&
                keySwapBlockStarted)
            {
                keySwapBlockStarted = false;
                sectionLine = string.Empty;
                keySwapLines.Clear();
                continue;
            }

            if (keySwapBlockStarted)
                keySwapLines.Add(line);
        }

        _keySwaps = new List<KeySwapSection>(keySwaps.Count);

        foreach (var keySwap in keySwaps)
        {
            _keySwaps.Add(KeySwapSection.FromIniKeySwapSection(keySwap));
        }

        return new List<KeySwapSection>(_keySwaps).AsReadOnly();
    }


    /// <summary>
    /// 将更新后的按键切换配置写回模组 ini，并重新读取以刷新缓存。
    /// 必须与已加载的按键切换数量一致，否则抛出异常。
    /// </summary>
    /// <param name="updatedKeySwaps">更新后的按键切换列表。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task SaveKeySwapConfiguration(ICollection<KeySwapSection> updatedKeySwaps,
        CancellationToken cancellationToken = default)
    {
        if (updatedKeySwaps.Count == 0)
            throw new ArgumentException("No key swaps to save.", nameof(updatedKeySwaps));

        if (updatedKeySwaps.Count != _keySwaps?.Count)
            throw new ArgumentException("Key swap count mismatch.", nameof(updatedKeySwaps));


        var fileLines = new List<string>();

        await using var fileStream =
            new FileStream(await GetIniPathAsync().ConfigureAwait(false), FileMode.Open, FileAccess.Read,
                FileShare.None);
        using (var reader = new StreamReader(fileStream))
        {
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
                fileLines.Add(line);
        }

        // 定位每个待更新节的起始行，用于后续按位置替换内容。
        var sectionStartIndexes = new List<int>();
        for (var i = 0; i < fileLines.Count; i++)
        {
            var currentLine = fileLines[i];
            if (updatedKeySwaps.Any(keySwap => IniConfigHelpers.IsSection(currentLine, keySwap.SectionName)))
                sectionStartIndexes.Add(i);
        }

        if (sectionStartIndexes.Count != updatedKeySwaps.Count)
            throw new InvalidOperationException("Key swap count mismatch.");

        if (sectionStartIndexes.Count == 0)
            throw new InvalidOperationException("No key swaps found.");

        // 从后向前处理各节：插入/删除行不会影响尚未处理节的行号。
        for (var i = sectionStartIndexes.Count - 1; i >= 0; i--)
        {
            var keySwap = updatedKeySwaps.ElementAt(i);
            var sectionStartIndex = sectionStartIndexes[i] + 1;

            var newForwardKeyWrittenIndex = -1;
            var newBackwardKeyWrittenIndex = -1;

            var oldForwardKeyIndex = -1;
            var oldBackwardKeyIndex = -1;

            // 在节内向下扫描；限制最多 8 行，仅作为防止无限循环的启发式上限。
            for (var lineIndex = sectionStartIndex; lineIndex < sectionStartIndex + 8; lineIndex++)
            {
                var line = fileLines[lineIndex];

                if (newForwardKeyWrittenIndex == -1 && IniConfigHelpers.IsIniKey(line, IniKeySwapSection.ForwardIniKey))
                {
                    var value = IniConfigHelpers.FormatIniKey(IniKeySwapSection.ForwardIniKey, keySwap.ForwardKey);
                    if (value is null)
                        continue;
                    fileLines[lineIndex] = value;

                    // 写入前进热键后，若同时定义了后退热键则紧跟其后插入。
                    if (keySwap.BackwardKey is null)
                        continue;

                    var backwardValue =
                        IniConfigHelpers.FormatIniKey(IniKeySwapSection.BackwardIniKey, keySwap.BackwardKey);
                    if (backwardValue is null)
                        continue;
                    newBackwardKeyWrittenIndex = lineIndex + 1;
                    fileLines.Insert(newBackwardKeyWrittenIndex, backwardValue);
                }

                // 已写入新的前进键后，再遇到的旧前进键将被删除。
                else if (newForwardKeyWrittenIndex != -1 && newForwardKeyWrittenIndex != lineIndex &&
                         IniConfigHelpers.IsIniKey(line, IniKeySwapSection.ForwardIniKey))
                {
                    oldForwardKeyIndex = lineIndex;
                }

                else if (newBackwardKeyWrittenIndex == -1 &&
                         IniConfigHelpers.IsIniKey(line, IniKeySwapSection.BackwardIniKey))
                {
                    var value = IniConfigHelpers.FormatIniKey(IniKeySwapSection.BackwardIniKey, keySwap.BackwardKey);
                    if (value is null)
                        continue;
                    fileLines[lineIndex] = value;

                    // 写入后退热键后，若同时定义了前进热键则紧跟其后插入。
                    if (keySwap.ForwardKey is null)
                        continue;
                    var forwardValue =
                        IniConfigHelpers.FormatIniKey(IniKeySwapSection.ForwardIniKey, keySwap.ForwardKey);
                    if (forwardValue is null)
                        continue;
                    newForwardKeyWrittenIndex = lineIndex + 1;
                    fileLines.Insert(newForwardKeyWrittenIndex, forwardValue);
                }

                // 已写入新的后退键后，再遇到的旧后退键将被删除。
                else if (newBackwardKeyWrittenIndex != -1 && newBackwardKeyWrittenIndex != lineIndex &&
                         IniConfigHelpers.IsIniKey(line, IniKeySwapSection.BackwardIniKey))
                {
                    oldBackwardKeyIndex = lineIndex;
                }

                else if (IniConfigHelpers.IsSection(line))
                {
                    break;
                }
            }

            if (newBackwardKeyWrittenIndex != -1 && newForwardKeyWrittenIndex != -1)
                throw new InvalidOperationException("Key bind writing error");

            if (oldBackwardKeyIndex != -1 && oldForwardKeyIndex != -1)
                throw new InvalidOperationException("key bind writing error");

            if (oldBackwardKeyIndex != -1)
                fileLines.RemoveAt(oldBackwardKeyIndex);
            else if (oldForwardKeyIndex != -1)
                fileLines.RemoveAt(oldForwardKeyIndex);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await using var writeStream =
            new FileStream(await GetIniPathAsync().ConfigureAwait(false), FileMode.Truncate, FileAccess.Write,
                FileShare.None);

        await using (var writer = new StreamWriter(writeStream))
        {
            foreach (var line in fileLines)
                await writer.WriteLineAsync(line).ConfigureAwait(false);
        }

        await ReadKeySwapConfiguration(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// 获取已缓存的按键切换配置；尚未加载时返回未找到错误。
    /// </summary>
    public KeySwapsResult GetKeySwaps()
    {
        if (_keySwaps is null)
            return new JasmError.NotFound("Key swap configuration not loaded");

        return _keySwaps.ToArray();
    }
}