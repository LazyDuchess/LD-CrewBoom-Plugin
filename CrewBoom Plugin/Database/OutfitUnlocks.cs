using System;
using System.Collections.Generic;
using System.IO;

namespace CrewBoom
{
    public enum OutfitUnlockType
    {
        Unlocked,
        Locked,
        Unlockable
    }

    public static class OutfitUnlocks
    {
        private const int OutfitCount = 4;
        private const int FormatVersion = 1;
        private const string FileExtension = ".cbo";
        private static readonly Dictionary<Guid, OutfitUnlockType[]> Policies = new Dictionary<Guid, OutfitUnlockType[]>(); // chars without outfit policy treat every outfit as unlocked, by default
        private static readonly Dictionary<Guid, byte> UnlockedMasks = new Dictionary<Guid, byte>();

        public static void ConfigureOutfit(Guid characterGuid, int outfitIndex, OutfitUnlockType unlockType)
        {
            Validate(characterGuid, outfitIndex);
            if (!Policies.TryGetValue(characterGuid, out var policies))
            {
                policies = new OutfitUnlockType[OutfitCount];
                Policies.Add(characterGuid, policies);
            }
            policies[outfitIndex] = unlockType;
        }

        public static bool IsOutfitUnlocked(Guid characterGuid, int outfitIndex)
        {
            Validate(characterGuid, outfitIndex);
            var type = GetPolicy(characterGuid, outfitIndex);
            if (type == OutfitUnlockType.Unlocked) return true;
            if (type == OutfitUnlockType.Locked) return false;
            return (ReadMask(characterGuid) & (1 << outfitIndex)) != 0; // unlockable outfits check saved mask for the current slot
        }

        public static bool UnlockOutfit(Guid characterGuid, int outfitIndex)
        {
            Validate(characterGuid, outfitIndex);
            if (GetPolicy(characterGuid, outfitIndex) != OutfitUnlockType.Unlockable ||
                CharacterSaveSlots.CurrentSaveSlotId < 0 || IsOutfitUnlocked(characterGuid, outfitIndex)) return false;
            byte mask = (byte)(ReadMask(characterGuid) | (1 << outfitIndex));
            if (!WriteMask(characterGuid, mask)) return false; // update cache
            UnlockedMasks[characterGuid] = mask;
            return true;
        }

        public static bool LockOutfit(Guid characterGuid, int outfitIndex)
        {
            Validate(characterGuid, outfitIndex);
            if (GetPolicy(characterGuid, outfitIndex) != OutfitUnlockType.Unlockable ||
                CharacterSaveSlots.CurrentSaveSlotId < 0 || !IsOutfitUnlocked(characterGuid, outfitIndex)) return false;
            byte mask = (byte)(ReadMask(characterGuid) & ~(1 << outfitIndex));
            if (!WriteMask(characterGuid, mask)) return false; // update cache
            UnlockedMasks[characterGuid] = mask;
            return true;
        }

        public static int GetUnlockedOutfitCount(Guid characterGuid)
        {
            if (characterGuid == Guid.Empty) throw new ArgumentException("Character GUID cannot be empty.", nameof(characterGuid));
            int count = 0;
            for (int i = 0; i < OutfitCount; i++) if (IsOutfitUnlocked(characterGuid, i)) count++;
            return count;
        }

        public static int GetAvailableOutfitOrFallback(Guid characterGuid, int requestedIndex)
        {
            if (requestedIndex >= 0 && requestedIndex < OutfitCount && IsOutfitUnlocked(characterGuid, requestedIndex))
                return requestedIndex;
            for (int i = 0; i < OutfitCount; i++)
                if (IsOutfitUnlocked(characterGuid, i)) return i;
            return 0; // Avoid a character without a usable model if all outfits are configured locked.
        }

        internal static void OnSlotChanged() => UnlockedMasks.Clear();

        private static OutfitUnlockType GetPolicy(Guid guid, int outfit)
        {
            return Policies.TryGetValue(guid, out var policies) ? policies[outfit] : OutfitUnlockType.Unlocked;
        }

        private static void Validate(Guid guid, int outfit)
        {
            if (guid == Guid.Empty) throw new ArgumentException("Character GUID cannot be empty.", nameof(guid));
            if (outfit < 0 || outfit >= OutfitCount) throw new ArgumentOutOfRangeException(nameof(outfit), "Outfits are indexed 0 through 3.");
        }

        private static string GetPath(Guid guid) => Path.Combine(CharacterSaveSlots.SAVE_PATH,
            CharacterSaveSlots.CurrentSaveSlotId.ToString(), guid + FileExtension);

        private static byte ReadMask(Guid guid)
        {
            if (UnlockedMasks.TryGetValue(guid, out var cached)) return cached;
            byte mask = 0;
            if (CharacterSaveSlots.CurrentSaveSlotId >= 0)
            {
                try
                {
                    string path = GetPath(guid);
                    if (File.Exists(path))
                    {
                        using (var reader = new BinaryReader(File.OpenRead(path)))
                        {
                            if (reader.ReadInt32() == FormatVersion) mask = (byte)(reader.ReadByte() & 0x0F); // check last four bits for outfit support
                            else CharacterSaveSlots.DebugLog.LogWarning($"Unsupported outfit save version for {guid}.");
                        }
                    }
                }

                catch (Exception ex) { CharacterSaveSlots.DebugLog.LogWarning($"Unable to load outfit data for {guid}: {ex.Message}"); }
            }
            UnlockedMasks[guid] = mask;
            return mask;
        }

        private static bool WriteMask(Guid guid, byte mask)
        {
            string path = GetPath(guid);
            string tempPath = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var writer = new BinaryWriter(File.Create(tempPath)))
                {
                    writer.Write(FormatVersion);
                    writer.Write(mask);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tempPath, path);
                return true;
            }
            catch (Exception ex)
            {
                CharacterSaveSlots.DebugLog.LogError($"Unable to save outfit data for {guid}: {ex.Message}");
                return false;
            }
        }
    }
}
