namespace Mnema.Common.Extensions;

public interface IHasMetadata
{
    MetadataBag Metadata { get; }
}

public static class IHasMetadataExtensions
{
    extension(IHasMetadata hasMetadata)
    {
        public T GetKey<T>(IMetadataKey<T> key) => hasMetadata.Metadata.GetKey(key);
        public void SetKey<T>(IMetadataKey<T> key, T value) => hasMetadata.Metadata.SetKey(key, value);
        public void SetIfNotPresent<T>(IMetadataKey<T> key, T value) => hasMetadata.Metadata.SetIfNotPresent(key, value);
    }
}
