using System;

namespace LilyMod
{
    public partial class SpiritMenu
    {
        readonly SpiritProfileStore profileStore = new SpiritProfileStore();
        readonly SpiritProfileCodec profileCodec = new SpiritProfileCodec(SpiritCatalog.Entries, SpiritCatalog.MigrateRemovedSlots);
        static int Profile() => HostSaveProfile.Current();
        // Existing diagnostics invoke this entry point; migration policy lives in Core.
        static string[] MigrateRemovedSpiritSlots(string[] source) => LegacySpiritSlots.Migrate(source);
        internal bool ProfileLoaded(int id) => id >= 1 && _profile == id;
        void LoadProfile(int id)
        {
            // Stop old-profile commands before replacing the inventory their
            // attack-token callback consumes. Room changes retain the profile.
            runtime.ShutdownMerchant();
            runtime.StopSessionCommands();
            Close();
            _profile = id;
            _saveBlocked = false;
            Loadout.RestoreSlots(new[] { "s5000", "", "", "", "", "" }, 0);
            Loadout.RefillAtRest();
            if (id < 0)
                return;
            try
            {
                var snapshot = profileStore.Read(SavePath);
                if (snapshot != null)
                    profileCodec.Restore(Loadout, snapshot);
            }
            catch (Exception e)
            {
                _saveBlocked = true;
                _message = "技能存档读取失败，使用默认装备；本次禁止覆盖原文件。";
                ModLog.Warn("Spirit load: " + e.Message);
            }
        }

        void Save()
        {
            if (_saveBlocked)
            {
                _message = "原技能存档异常，本次仅临时修改，未覆盖文件。";
                return;
            }

            if (_profile < 0)
            {
                _message = "尚未识别存档槽，未写入磁盘。";
                return;
            }

            try
            {
                profileStore.Write(SavePath, profileCodec.Capture(Loadout));
                _message = "装备已保存到当前存档槽。";
            }
            catch (Exception e)
            {
                _message = "技能存档保存失败：" + e.Message;
                ModLog.Warn(_message);
            }
        }
    }
}
