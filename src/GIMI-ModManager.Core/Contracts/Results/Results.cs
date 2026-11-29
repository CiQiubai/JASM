using GIMI_ModManager.Core.Entities.Mods.Contract;

namespace GIMI_ModManager.Core.Contracts.Results;

/// <summary>
/// Marker for a successful operation.
/// </summary>
public readonly struct Success
{
}

/// <summary>
/// Closed error hierarchy. The single failure case of every result union; the concrete
/// reason is carried by a derived type. Being closed keeps the switch exhaustiveness analyzable.
/// </summary>
public closed record JasmError(string Message)
{
    public sealed record NotFound(string Message = "Not found") : JasmError(Message);

    public sealed record ModNotFound(Guid ModId) : JasmError($"Could not find mod with id {ModId}");

    public sealed record Conflict(string Message) : JasmError(Message);

    public sealed record Unexpected(string Message, Exception? Exception = null) : JasmError(Message);
}

// Core services
public union TransferModsResult(Success, JasmError[]);

public union LegacyModSettingsResult(ModSettings, JasmError);

public union KeySwapsResult(KeySwapSection[], JasmError);

// WinUI services. The payload types all live in Core, so the unions do too,
// which keeps them covered by JASM.Tests.
public union SetSkinOverrideResult(Success, JasmError);

public union GetModSettingsResult(ModSettings, JasmError);

public union SaveKeySwapsResult(Success, JasmError);

public union GetKeySwapsResult(KeySwapSection[], JasmError);

public union StartSelfUpdateResult(Success, JasmError[]);
