CREATE OR ALTER PROCEDURE dbo.PreviewExample
AS
BEGIN
    SELECT m.MaterialId, p.PlantCode
    INTO #Work
    FROM dbo.Material AS m
    INNER JOIN dbo.PlantMaterial AS p ON p.MaterialId = m.MaterialId;

    INSERT dbo.Result (MaterialId, PlantCode)
    SELECT MaterialId, PlantCode FROM #Work;
END;
GO
