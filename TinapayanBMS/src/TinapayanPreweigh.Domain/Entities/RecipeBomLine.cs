namespace TinapayanPreweigh.Domain.Entities;

/// <summary>One line of a made ingredient's BOM, as the last sync copied it: its sub-assembly's lines, then its add-ins.</summary>
public sealed class RecipeBomLine
{
    public int Id { get; set; }

    /// <summary>The made ingredient.</summary>
    public int IngredientId { get; set; }

    /// <summary>Where the line sits in its BOM, from 0.</summary>
    public int SortOrder { get; set; }

    public int ComponentIngredientId { get; set; }

    public decimal Grams { get; set; }

    public bool IsAddIn { get; set; }
}
