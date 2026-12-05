using Dalamud.Game.Text.SeStringHandling;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices.Enums;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Dagobert;

internal static class ItemNameResolver
{
    private static readonly Lazy<ExcelSheet<Item>> Items = new(() => Svc.Data.GetExcelSheet<Item>());
    private static readonly HashSet<uint> AdditionalAutoSaleCategories =
    [
        (uint)ItemUICategoryEnum.Roof,
        (uint)ItemUICategoryEnum.ExteriorWall,
        (uint)ItemUICategoryEnum.Window,
        (uint)ItemUICategoryEnum.Door,
        (uint)ItemUICategoryEnum.RoofDecoration,
        (uint)ItemUICategoryEnum.ExteriorWallDecoration,
        (uint)ItemUICategoryEnum.Placard,
        (uint)ItemUICategoryEnum.Fence,
        (uint)ItemUICategoryEnum.InteriorWall,
        (uint)ItemUICategoryEnum.Flooring,
        (uint)ItemUICategoryEnum.CeilingLight,
        (uint)ItemUICategoryEnum.OutdoorFurnishing,
        (uint)ItemUICategoryEnum.Furnishing,
        (uint)ItemUICategoryEnum.Table,
        (uint)ItemUICategoryEnum.Tabletop,
        (uint)ItemUICategoryEnum.WallMounted,
        (uint)ItemUICategoryEnum.Rug,
    ];

    public static bool TryGetItemId(string itemName, string rawItemName, out uint itemId)
    {
        var normalizedItemName = NormalizeItemName(itemName);

        itemId = ResolveItemId(normalizedItemName, itemName);
        if (itemId == 0)
            itemId = ResolveItemId(normalizedItemName, rawItemName);

        return itemId != 0;
    }

    public static string GetItemName(uint itemId)
    {
        if (Items.Value.TryGetRow(itemId, out var item))
            return item.Name.GetText();

        return $"Unknown item ({itemId})";
    }

    public static bool CanStack(uint itemId)
    {
        return Items.Value.TryGetRow(itemId, out var item) && item.StackSize > 1;
    }

    public static bool IsEligibleForAutomaticSale(uint itemId)
    {
        return Items.Value.TryGetRow(itemId, out var item)
               && item.StackSize == 1
               && (item.EquipSlotCategory.RowId != 0
                   || AdditionalAutoSaleCategories.Contains(item.ItemUICategory.RowId))
               && !item.IsUntradable;
    }

    public static bool IsLevelOneEquippable(uint itemId)
    {
        return Items.Value.TryGetRow(itemId, out var item)
               && item.LevelItem.RowId == 1
               && item.EquipSlotCategory.RowId != 0;
    }

    private static uint ResolveItemId(string normalizedItemName, string rawItemName)
    {
        var exactMatch = Items.Value
          .Where(item => item.Name.GetText().Equals(normalizedItemName, StringComparison.OrdinalIgnoreCase))
          .Select(item => item.RowId)
          .FirstOrDefault();

        if (exactMatch != 0)
            return exactMatch;

        return Items.Value
          .Select(item => new
          {
              item.RowId,
              Name = item.Name.GetText(),
          })
          .Where(item => item.Name.Length > 0 && rawItemName.Contains(item.Name, StringComparison.OrdinalIgnoreCase))
          .OrderByDescending(item => item.Name.Length)
          .Select(item => item.RowId)
          .FirstOrDefault();
    }

    private static string NormalizeItemName(string itemName)
    {
        var normalizedItemName = itemName.Replace("\uE03C", string.Empty).Trim();

        try
        {
            var text = SeString.Parse(Encoding.UTF8.GetBytes(normalizedItemName)).GetText().Trim();
            if (!string.IsNullOrEmpty(text))
                normalizedItemName = text;
        }
        catch
        {
            // Plain text and malformed SeString both fall back to visible substring matching.
        }

        return normalizedItemName;
    }
}
