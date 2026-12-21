// F1 (Configuration Manager) lists settings alphabetically unless told otherwise. This gives every setting the order
// in which the mod declares it, so the main switch comes first and related settings stay together. Settings that
// already have an order keep theirs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;

internal static class SettingOrder
{
    // Read by Configuration Manager by name.
    internal sealed class ConfigurationManagerAttributes
    {
        public int? Order;
    }

    private static readonly FieldInfo DescriptionField = AccessTools.Field(typeof(ConfigEntryBase), "<Description>k__BackingField");
    private static readonly Dictionary<Type, FieldInfo> OrderFields = new Dictionary<Type, FieldInfo>();

    internal static void Apply(ConfigFile config)
    {
        if (DescriptionField == null) return;
        var order = 1000;
        foreach (var key in config.Keys)
        {
            var entry = config[key];
            var description = entry.Description;
            var tags = description?.Tags;
            object attributes = null;
            if (tags != null)
            {
                for (var i = 0; i < tags.Length; i++)
                {
                    var t = tags[i];
                    if (t != null && t.GetType().Name == "ConfigurationManagerAttributes")
                    {
                        attributes = t;
                        break;
                    }
                }
            }
            if (attributes != null)
            {
                var type = attributes.GetType();
                if (!OrderFields.TryGetValue(type, out var orderField))
                    OrderFields[type] = orderField = AccessTools.Field(type, "Order");
                if (orderField != null && orderField.GetValue(attributes) == null) orderField.SetValue(attributes, order);
            }
            else
            {
                var nextTags = tags == null || tags.Length == 0
                    ? new object[] { new ConfigurationManagerAttributes { Order = order } }
                    : tags.Concat(new object[] { new ConfigurationManagerAttributes { Order = order } }).ToArray();
                DescriptionField.SetValue(entry, new ConfigDescription(description?.Description ?? "", description?.AcceptableValues, nextTags));
            }
            order--;
        }
    }
}
