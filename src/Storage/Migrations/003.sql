-- Preserve a provider's comparison price separately from the dated trade.
ALTER TABLE Prices ADD COLUMN PreviousClose TEXT;
