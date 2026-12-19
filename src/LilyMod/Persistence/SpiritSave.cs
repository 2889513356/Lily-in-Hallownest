namespace LilyMod
{
    public class SpiritSave
    {
        public int Version = 1;
        public int ActiveSet;
        public string[] Slots;
        public int EleineUses = 70;
        public int GroaUses = 15;
        public int ShadowUses = 40;
        // XmlSerializer runs field initializers for legacy Version=1 saves.
        // Missing this new element therefore restores the original full stock.
        public int WesternMerchantUses = 50;
        public int SiegridUses = 13;
        public int ArcherUses = 16;
        public int VillageUses = 12;
        public int FlowerUses = 12;
        public int HeadlessUses = 12;
        public int SlimeUses = 18;
        public int GasUses = 12;
        public int ToadUses = 16;
        public int RisingUses = 14;
        public int ShieldUses = 11;
        public int GraveUses = 13;
        public int DogUses = 60;
        public int MimicUses = 10;
        public int GargoyleUses = 12;
    }
}
