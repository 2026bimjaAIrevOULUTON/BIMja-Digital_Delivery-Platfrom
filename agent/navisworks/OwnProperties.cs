// Navisworks: a tab of your own properties on an item. Only the COM side of the API can write one. This file is left out (BIMJA_COM not
// defined) when it does not compile on a Navisworks; everything else works without it.
#if BIMJA_COM
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Navisworks.Api;
using Autodesk.Navisworks.Api.ComApi;
using Autodesk.Navisworks.Api.Interop.ComApi;

namespace BIMja.Agent.Navisworks
{
    static class Own
    {
        public static void Set(ModelItem item, string tab, Dictionary<string, object> values)
        {
            var state = ComApiBridge.State; var node = (InwGUIPropertyNode2)state.GetGUIPropertyNode(ComApiBridge.ToInwOaPath(item), true); int own = 0, at = 0;
            foreach (InwGUIAttribute2 a in node.GUIAttributes()) if (a.UserDefined) { own++; if (string.Equals(a.ClassUserName, tab, StringComparison.OrdinalIgnoreCase)) { at = own; break; } } // 0 adds a tab, 1 and up replaces the own tab with that number
            var all = (InwOaPropertyVec)state.ObjectFactory(nwEObjectType.eObjectType_nwOaPropertyVec, null, null);
            foreach (var v in values) { var p = (InwOaProperty)state.ObjectFactory(nwEObjectType.eObjectType_nwOaProperty, null, null); p.name = Safe(v.Key); p.UserName = v.Key; p.value = v.Value is long n ? n >= int.MinValue && n <= int.MaxValue ? (object)(int)n : (double)n : v.Value is double || v.Value is bool || v.Value is string ? v.Value : v.Value == null ? "" : Json.Write(v.Value); all.Properties().Add(p); }
            node.SetUserDefined(at, tab, Safe(tab), all);
        }
        static string Safe(string s) => "BIMja_" + new string(s.Select(c => char.IsLetterOrDigit(c) && c < 128 ? c : '_').ToArray());
    }
}
#endif
