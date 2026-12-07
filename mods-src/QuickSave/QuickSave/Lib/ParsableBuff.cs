using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuickSave.Lib
{
    public class ParsableBuff
    {
        public string Id;
        public string Source;
        public string DisplaySource;
        public int Duration;
        public string? IconTexture = null;
        public Color[]? IconTextureData = null;
        public int IconSheetIndex;
        public ParsableBuffEffect? Effect;
        public bool IsDebuff;
        public string DisplayName;
        public string Description;
    }
}
