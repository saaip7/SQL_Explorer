CREATE OR ALTER PROCEDURE dbo.PreviewExample
AS
BEGIN
    SELECT m.MaterialId, p.PlantCode,
           CASE WHEN t.Description IS NULL THEN 'Unknown'
                ELSE t.Description END AS Description
    INTO #Work
    FROM dbo.Material AS m
    INNER JOIN dbo.PlantMaterial AS p ON p.MaterialId = m.MaterialId
    LEFT JOIN dbo.MaterialText AS t ON t.MaterialId = m.MaterialId
    WHERE p.PlantCode <> '';

    INSERT dbo.Result (MaterialId, PlantCode, Description)
    SELECT MaterialId, PlantCode, Description FROM #Work;
END;
GO
