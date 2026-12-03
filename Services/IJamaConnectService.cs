using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TestCaseEditorApp.MVVM.Models;

namespace TestCaseEditorApp.Services
{
    /// <summary>
    /// Interface for Jama Connect service following Architectural Guide AI patterns
    /// Provides testable abstraction over Jama REST API integration
    /// </summary>
    public interface IJamaConnectService
    {
        /// <summary>
        /// Whether the service has been properly configured with authentication
        /// </summary>
        bool IsConfigured { get; }

        /// <summary>
        /// Get all projects accessible to the current user
        /// </summary>
        Task<List<JamaProject>> GetProjectsAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Get requirements for a specific project
        /// </summary>
        Task<List<JamaItem>> GetRequirementsAsync(int projectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Convert Jama items to requirements using standard processing
        /// </summary>
        Task<List<Requirement>> ConvertToRequirementsAsync(List<JamaItem> jamaItems);

        /// <summary>
        /// Convert Jama items to requirements with enhanced enum decoding
        /// </summary>
        Task<List<Requirement>> ConvertToRequirementsWithEnumDecodingAsync(List<JamaItem> items, int projectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Test API connectivity and authentication
        /// </summary>
        Task<(bool Success, string Message)> TestConnectionAsync();

        /// <summary>
        /// Clear expired token and get a new one
        /// </summary>
        Task<bool> RefreshExpiredTokenAsync();

        /// <summary>
        /// Get all attachments for a project using cookbook-compliant approach
        /// Iterates through all items and checks each for attachments
        /// </summary>
        Task<List<JamaAttachment>> GetProjectAttachmentsAsync(int projectId, CancellationToken cancellationToken = default, Action<int, int, string>? progressCallback = null, string projectName = "");

        /// <summary>
        /// Get limited attachments for a project (for faster automatic scanning)
        /// </summary>
        Task<List<JamaAttachment>> GetProjectAttachmentsLimitedAsync(
            int projectId,
            int maxItems = 20,
            CancellationToken cancellationToken = default,
            Action<int, int, string>? progressCallback = null,
            string projectName = "");

        /// <summary>
        /// Download attachment by ID
        /// </summary>
        Task<byte[]?> DownloadAttachmentAsync(int attachmentId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Create a test case in Jama Connect
        /// </summary>
        Task<(bool Success, string Message, int? TestCaseId)> CreateTestCaseAsync(int projectId, JamaTestCaseRequest testCase, CancellationToken cancellationToken = default);

        /// <summary>
        /// Import multiple test cases to Jama Connect
        /// </summary>
        Task<(bool Success, string Message, List<int> CreatedIds)> ImportTestCasesAsync(int projectId, List<JamaTestCaseRequest> testCases, CancellationToken cancellationToken = default);

        /// <summary>
        /// Get test case item type ID for a project
        /// </summary>
        Task<(bool Success, int? TestCaseItemType)> GetTestCaseItemTypeAsync(int projectId, CancellationToken cancellationToken = default);

        Task<JamaDraftOptions> GetDraftPublicationOptionsAsync(int projectId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<JamaRequirementTreeItem>> GetRequirementTreeItemsAsync(int projectId, CancellationToken cancellationToken = default);
        Task<JamaContainerCreationOptions> GetDraftContainerCreationOptionsAsync(int projectId, CancellationToken cancellationToken = default);
        Task<int> CreateDraftContainerAsync(JamaCreateContainerRequest request, CancellationToken cancellationToken = default);
        Task<JamaProjectSchemaIndex> GetProjectSchemaIndexAsync(int projectId, CancellationToken cancellationToken = default);
        Task ValidateDraftDestinationAsync(int projectId, int containerId, int itemTypeId,
            IReadOnlyList<int> requirementIds, CancellationToken cancellationToken = default);
        Task<int> CreateDraftTestCaseAsync(int projectId, int containerId, int itemTypeId,
            string name, string description, CancellationToken cancellationToken = default);
        Task ValidateStructuredTestCaseTypeAsync(int projectId, int itemTypeId, CancellationToken cancellationToken = default);
        Task ValidateExistingDraftTestCaseAsync(int projectId, int containerId, int itemTypeId,
            int testCaseId, CancellationToken cancellationToken = default);
        Task<int> CreateStructuredDraftTestCaseAsync(int projectId, int containerId, int itemTypeId,
            string name, string description, IReadOnlyList<JamaDraftStep> steps, CancellationToken cancellationToken = default);
        Task LinkDraftTestCaseAsync(int projectId, int requirementId, int testCaseId,
            int relationshipTypeId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Get requirement item type ID for a project
        /// </summary>
        Task<(bool Success, int? RequirementItemType)> GetRequirementItemTypeAsync(int projectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the total count of project items for a specific Jama item type.
        /// </summary>
        Task<int> GetProjectItemCountAsync(int projectId, int itemTypeId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Create a requirement item in Jama Connect
        /// </summary>
        Task<(bool Success, string Message, int? JamaItemId)> CreateRequirementAsync(int projectId, Requirement requirement, int? preferredParentContainerId = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Load Jama containers that can host imported requirements.
        /// </summary>
        Task<List<JamaItem>> GetRequirementContainerOptionsAsync(int projectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Create a Jama container that can host imported requirements.
        /// </summary>
        Task<int?> CreateRequirementContainerAsync(int projectId, string name, int? parentContainerId = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Search Jama items using the abstract items endpoint with a text contains filter.
        /// </summary>
        Task<List<JamaItem>> SearchAbstractItemsAsync(
            int projectId,
            string? contains = null,
            int maxResults = 20,
            List<string>? includeParams = null);

        /// <summary>
        /// Persist extracted requirements directly into Jama Connect
        /// </summary>
        Task<(int CreatedCount, int FailedCount)> ImportRequirementsToJamaAsync(
            int projectId,
            IReadOnlyList<Requirement> requirements,
            int? preferredParentContainerId = null,
            CancellationToken cancellationToken = default,
            Action<int, int, int, string?>? progressCallback = null);

        /// <summary>
        /// Probe Jama requirement lookup fields and picklist mappings for fast schema diagnostics.
        /// </summary>
        Task<JamaLookupFieldProbeReport> ProbeRequirementLookupFieldsAsync(
            int projectId,
            int maxLookupFields = 20,
            CancellationToken cancellationToken = default);
    }
}