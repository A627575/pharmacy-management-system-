namespace Pharmacy.Dtos
{
	public class ImportCsvDto
	{
		// the whole CSV file as text (first line = column names)
		public string Csv { get; set; } = string.Empty;
	}

	public class ImportResultDto
	{
		public int MedicinesAdded { get; set; }
		public int MedicinesExisting { get; set; }
		public int BatchesAdded { get; set; }
		public int RowsWithErrors { get; set; }
		public List<string> Errors { get; set; } = new();
	}
}
