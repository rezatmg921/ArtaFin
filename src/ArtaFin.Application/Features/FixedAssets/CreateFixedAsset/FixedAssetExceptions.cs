namespace ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;

public sealed class FixedAssetNumberAlreadyExistsException(string assetNumber)
    : Exception($"Fixed asset number '{assetNumber}' already exists in this financial book.");

public sealed class FixedAssetAccountInvalidException(string message) : Exception(message);