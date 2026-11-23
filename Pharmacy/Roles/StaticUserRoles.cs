namespace Pharmacy.Roles
{
	public class StaticUserRoles
	{
		public const string ADMIN = "ADMIN";
		public const string PATIENT = "PATIENT";
		public const string PHARMACIST = "PHARMACIST";
		public const string CASHIER = "CASHIER";
		public const string INVENTORY = "INVENTORY";
		public const string ACCOUNTANT = "ACCOUNTANT";

		// Admin or Pharmacist: prescriptions, sale voids, sales returns
		public const string MANAGERS = ADMIN + "," + PHARMACIST;

		// Medicine catalog, suppliers, purchasing, stock
		public const string INVENTORY_TEAM = ADMIN + "," + PHARMACIST + "," + INVENTORY;

		// People who make bills at the counter
		public const string SELLERS = ADMIN + "," + PHARMACIST + "," + CASHIER;

		// Customer ledger, expenses, closing
		public const string MONEY = ADMIN + "," + PHARMACIST + "," + CASHIER + "," + ACCOUNTANT;

		// Reports and supplier payments
		public const string FINANCE = ADMIN + "," + PHARMACIST + "," + ACCOUNTANT;

		// Everybody who works at the pharmacy
		public const string STAFF = ADMIN + "," + PHARMACIST + "," + CASHIER + "," + INVENTORY + "," + ACCOUNTANT;
	}
}
