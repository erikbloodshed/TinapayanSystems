namespace TinapayanBMS.ApplicationCore.Planning;

// TinapayanRMS's enums the plan works with, copied from its Domain/Enums (2026-10-31). The copy keeps them as RMS's names
// (strings, as the Recipe API sends them); PlanningData turns them into these.

/// <summary>Which of a section's two piece-size figures was typed in RMS; the other is worked out from the batch weight.</summary>
public enum UsageAuthoredField
{
    WeightPerPiece,
    Yield,
}

/// <summary>How an RMS ingredient comes to the business: purchased, made from a BOM, or cut from another ingredient.</summary>
public enum IngredientSource
{
    Purchased,
    Made,
    Linked,
}
