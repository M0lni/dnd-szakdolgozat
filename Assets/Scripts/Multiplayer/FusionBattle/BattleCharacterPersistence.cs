using System;
using System.Collections.Generic;

namespace DnD.Multiplayer
{
    // Network data can only overwrite an original explicitly imported on THIS machine.
    public static class BattleCharacterPersistence
    {
        public static CharacterData SaveOwned(SharedCharacterRecord record, int localPlayer, ISet<string> importedHere,
            BattlePlayerStore store, string portrait = null, string icon = null)
        {
            if (!BattleCharacterAuthority.CanWriteOriginal(record, localPlayer, importedHere))
                throw new InvalidOperationException("This original file was not imported by this player. No file was written.");
            var edited = BattleCharacterAuthority.ValidateAndCopy(record.character);
            RestoreLocalImages(edited, store.Load(edited.id));
            store.SaveCharacter(edited, portrait, icon);
            return edited;
        }
        public static void RestoreLocalImages(CharacterData value, CharacterData local)
        {
            value.portraitFileName = local.portraitFileName; value.portraitHash = local.portraitHash;
            value.iconFileName = local.iconFileName; value.iconHash = local.iconHash;
            value.portraitImagePath = local.portraitImagePath; value.tokenImagePath = local.tokenImagePath;
        }
    }
}
