using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>The wastage reports and adjustments, each written with its lines.</summary>
public interface IStockAdjustmentRepository
{
    Task<IReadOnlyList<StockAdjustment>> ListAsync(CancellationToken cancellationToken);

    Task<StockAdjustment?> FindAsync(int id, CancellationToken cancellationToken);

    Task<int> SaveAsync(StockAdjustment adjustment, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>Locks the form's row to the end of the transaction: two saves or posts of it take turns.</summary>
    Task LockAsync(int id, CancellationToken cancellationToken);
}

/// <summary>The count sheets, each written with its lines.</summary>
public interface ICountSheetRepository
{
    Task<IReadOnlyList<CountSheet>> ListAsync(CancellationToken cancellationToken);

    Task<CountSheet?> FindAsync(int id, CancellationToken cancellationToken);

    Task<int> SaveAsync(CountSheet sheet, CancellationToken cancellationToken);
}

/// <summary>The stock transfers, each written with its lines.</summary>
public interface IStockTransferRepository
{
    Task<IReadOnlyList<StockTransfer>> ListAsync(CancellationToken cancellationToken);

    Task<StockTransfer?> FindAsync(int id, CancellationToken cancellationToken);

    Task<int> SaveAsync(StockTransfer transfer, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
