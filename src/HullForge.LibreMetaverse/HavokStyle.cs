namespace HullForge.LibreMetaverse
{
    /// <summary>The Analyze "Method" choice from the official (Havok) viewer's Physics tab.</summary>
    public enum HavokMethod
    {
        /// <summary>Best for curved, organic shapes.</summary>
        Surface,

        /// <summary>Best for objects with sharp angles and a clear inside and outside.</summary>
        Solid,

        /// <summary>Best for very complex shapes, such as trees and branches.</summary>
        Wrap,
    }

    /// <summary>The Analyze "Quality" choice from the official (Havok) viewer's Physics tab.</summary>
    public enum HavokQuality
    {
        /// <summary>Lower resolution; trades accuracy for speed.</summary>
        Preview,

        /// <summary>Higher resolution; trades speed for accuracy.</summary>
        High,
    }
}
