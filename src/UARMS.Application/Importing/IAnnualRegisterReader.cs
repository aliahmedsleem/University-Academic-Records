namespace UARMS.Application.Importing;

// Read-only preview. The reader must not modify the workbook or persist any grades.
public interface IAnnualRegisterReader
{
    Task<AnnualRegisterPreview> ReadAsync(Stream workbook, string fileName, CancellationToken cancellationToken);
}
