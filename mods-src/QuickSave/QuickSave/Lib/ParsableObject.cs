using StardewValley;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Schema;
using System.Xml.Serialization;

namespace QuickSave.Lib
{
    //We need this because parsing Item directly will fail at converting inherited types like BreakableContainer to Object during deserialization
    [XmlRoot("object")]
    public struct ParsableObject
    {
        public StardewValley.Object? Object;

        public static implicit operator StardewValley.Object?(ParsableObject parsable)
            => parsable.Object;

        public static explicit operator ParsableObject(StardewValley.Object obj)
            => new ParsableObject() { Object = obj };
    }
}
