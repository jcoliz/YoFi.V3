namespace YoFi.V3.Tests.Functional.Infrastructure;

/// <summary>
/// Central registry of all ObjectStore keys used across functional tests.
/// </summary>
/// <remarks>
/// This class provides a single source of truth for all object store keys,
/// preventing duplication and typos. All step classes should reference these
/// constants rather than using string literals.
/// </remarks>
public static class ObjectStoreKeys
{
    #region User and Authentication Keys

    /// <summary>
    /// The full username (with __TEST__ prefix) of the currently logged-in user.
    /// </summary>
    public const string LoggedInAs = "LoggedInAs";

    /// <summary>
    /// The friendly name (short name) of the currently logged-in user (e.g., "alice", "bob", "I").
    /// </summary>
    /// <remarks>
    /// This is the friendly name used when creating credentials, allowing lookup in the credentials dictionary.
    /// Stored alongside LoggedInAs to enable operations that require credential lookup.
    /// </remarks>
    public const string LoggedInAsFriendlyName = "LoggedInAsFriendlyName";

    /// <summary>
    /// The full username (with __TEST__ prefix) used for Test Control API setup operations.
    /// </summary>
    /// <remarks>
    /// This key is independent of the browser session. It is set by login and workspace
    /// entitlement setup steps so that test seeding can occur before or after browser login.
    /// </remarks>
    public const string TestControlUser = "TestControlUser";

    #endregion

    #region Workspace Keys

    /// <summary>
    /// The currently selected workspace name (with __TEST__ prefix).
    /// </summary>
    public const string CurrentWorkspace = "CurrentWorkspaceName";

    /// <summary>
    /// The new workspace name after a rename operation (with __TEST__ prefix).
    /// </summary>
    public const string NewWorkspaceName = "NewWorkspaceName";

    #endregion

    #region Transaction Keys

    /// <summary>
    /// The payee name of the last created or referenced transaction.
    /// </summary>
    public const string TransactionPayee = "TransactionPayee";

    /// <summary>
    /// The amount of the last created or referenced transaction (as string).
    /// </summary>
    public const string TransactionAmount = "TransactionAmount";

    /// <summary>
    /// The category of the last created or referenced transaction.
    /// </summary>
    public const string TransactionCategory = "TransactionCategory";

    /// <summary>
    /// The memo of the last created or referenced transaction.
    /// </summary>
    public const string TransactionMemo = "TransactionMemo";

    /// <summary>
    /// The source of the last created or referenced transaction.
    /// </summary>
    public const string TransactionSource = "TransactionSource";

    /// <summary>
    /// The external ID of the last created or referenced transaction.
    /// </summary>
    public const string TransactionExternalId = "TransactionExternalId";

    /// <summary>
    /// The unique key (Guid as string) of the last created or referenced transaction.
    /// </summary>
    public const string TransactionKey = "TransactionKey";

    /// <summary>
    /// Collection of GUIDs of the last seeded transactions.
    /// </summary>
    public const string ExistingTransactionKeys = "ExistingTransactionKeys";

    /// <summary>
    /// Collection of entire transactions of the last seeded transactions.
    /// </summary>
    public const string ExistingTransactions = "ExistingTransactions";

    /// <summary>
    /// Collection of keys of the last transactions we have operated on.
    /// </summary>
    public const string AffectedTransactionKeys = "AffectedTransactionKeys";

    /// <summary>
    /// Collection of applied transaction filters.
    /// </summary>
    public const string AppliedTransactionFilters = "AppliedTransactionFilters";

    #endregion

    #region Permission Check Keys

    /// <summary>
    /// Boolean flag indicating whether user has access to a workspace (for negative tests).
    /// </summary>
    public const string HasWorkspaceAccess = "HasWorkspaceAccess";

    /// <summary>
    /// Boolean flag indicating whether user can delete a workspace (for permission tests).
    /// </summary>
    public const string CanDeleteWorkspace = "CanDeleteWorkspace";

    /// <summary>
    /// Boolean flag indicating whether user can make desired changes (for permission tests).
    /// </summary>
    public const string CanMakeDesiredChanges = "CanMakeDesiredChanges";

    #endregion

    #region Edit Mode Keys

    /// <summary>
    /// The current edit mode context (e.g., "CreateModal", "TransactionDetailsPage").
    /// </summary>
    public const string EditMode = "EditMode";

    #endregion

    #region Bank Import Keys

    /// <summary>
    /// File path to a generated OFX file for import testing.
    /// </summary>
    public const string OfxFilePath = "OfxFilePath";

    /// <summary>
    /// File path to an exported native YoFi workbook.
    /// </summary>
    public const string WorkbookFilePath = "WorkbookFilePath";

    /// <summary>
    /// Test-owned temporary download directory to remove after file cleanup.
    /// </summary>
    public const string DownloadDirectory = "DownloadDirectory";

    /// <summary>
    /// Collection of payee names from recently-uploaded transactions.
    /// </summary>
    public const string UploadedTransactionPayees = "UploadedTransactionPayees";

    /// <summary>
    /// Statistics displayed upon completion of the import process, in the confirmation dialog
    /// </summary>
    public const string ImportStatisticsDto = "ImportStatisticsDto";

    #endregion

    #region Payee Rule Keys

    /// <summary>
    /// Collection of expected payee rules after seeding or creation.
    /// </summary>
    public const string ExpectedPayeeRules = "ExpectedPayeeRules";

    /// <summary>
    /// The payee of the last deleted payee rule.
    /// </summary>
    public const string DeletedPayee = "DeletedPayee";

    /// <summary>
    /// The category of the last created payee rule.
    /// </summary>
    /// <remarks>
    /// If multiple rules are created in the same operation, this key provides the category of the FIRST rule in the sequence.
    /// </remarks>
    public const string PayeeRuleCategory = "PayeeRuleCategory";

    #endregion

    #region Report Keys

    /// <summary>
    /// The currently selected report name, e.g. "Expenses Detail"
    /// </summary>
    public const string SelectedReport = "SelectedReport";

    /// <summary>
    /// The most recently created report name, e.g. "Expenses Detail (Custom 1)"
    /// </summary>
    public const string CreatedReport = "CreatedReport";

    /// <summary>
    /// The currently selected report year.
    /// </summary>
    public const string SelectedReportYear = "SelectedReportYear";

    /// <summary>
    /// The currently selected report granularity (e.g., "annual" or "monthly").
    /// </summary>
    public const string SelectedReportGranularity = "SelectedReportGranularity";

    /// <summary>
    /// The currently selected report depth.
    /// </summary>
    public const string SelectedReportDepth = "SelectedReportDepth";

    #endregion

    public const string ModalTitle = "ModalTitle";
}
