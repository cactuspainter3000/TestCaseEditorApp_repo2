# Comprehensive AI Architectural Guide 🤖
> **Complete implementation patterns, dependency chains, and decision trees for AI agents**  
> **Purpose**: Single source of truth for architectural implementation patterns

---

## 🎯 PRODUCT DIRECTION — R2T2

**R2T2** means **Requirements to Test Cases Tool**. This is the intended product name and workflow direction; the existing solution, project, assembly, and code identifiers are unchanged until a separate technical rename is approved.

The application should let a Systems Engineer choose how to provide requirements:

1. Import requirements from a Jama project.
2. Enter requirements manually.
3. Import source documents, identify each document's level (L0 or L1), find and process its requirements, and send the reviewed requirements to Jama.

All three paths feed the existing requirement analysis and test-case creation workflow. Test cases are created from processed requirements and retain traceability to those requirements. Document-derived requirements retain their source document, L0/L1 level, and source location so their provenance remains reviewable after processing and Jama export.

**Available in Workshop > Requirement Extraction:** Select L0 or L1 under **Local document level**, then choose a local file to extract. Candidates appear unchecked in **Qualification Review**, with their document level, filename, and any source section identified during extraction. Check the candidates to keep, optionally process them with AI, and use **Add Selected to Workspace**. The pinned diagnostic utility and Jama attachment extraction remain separate.

**Jama publication:** In the Workshop requirement view, stage the reviewed L0/L1 requirement and choose **Preview Jama Publication**. The preview shows the workspace's Jama project ID, Name, and Description. Classification and available provenance are appended to Jama Description rather than assuming tenant-specific custom fields; item type and placement use the existing Jama create flow. Publication is one requirement at a time and requires **Publish to Jama**. A confirmed creation records the Jama item ID without replacing local requirement identifiers. Save the workspace to persist that link.

**Saving:** Use **Save Project** in the top application bar. A successful save displays **Last save succeeded** beside the button; save errors appear there instead. Saving updates the local workspace file and does not publish to Jama.

**Test-case generation:** In **Requirement Record**, select the requirement using **Requirement Record Navigation**, open **Test Case**, and choose **Generate Test Cases**. Generation uses the project's AnythingLLM workspace and appends cases linked to the selected requirement, retaining existing cases. Review **Generation / Validation Output**, the case count, and each case's steps and expected results. Use **Save Project**, reopen the same project, and verify the case IDs and linked requirement remain intact. Generation does not publish to Jama.

**Generation fidelity:** The single-requirement and batch prompts treat the supplied requirement as the baseline, not a request for another requirements review. Both include allowlisted local supporting paragraphs, tables, OCR text, recorded answers (including assumption flags), verification context and source references; they exclude AI rewrites, engineering-review drafts and previous cases. Document/image paths are not included as source references (document filenames only); free text is not redacted. Referenced documents must actually be available before their contents can support criteria. Shared prompt rules prohibit invented thresholds, timings, UI/software variants and unrelated obligations, require objective evidence/source basis in step notes, and distinguish implemented sequences from separate manual actions. Essential unavailable sources/configurations/criteria must be identified as `INCOMPLETE DRAFT:` in case and affected step notes, with explicit TBD values instead of invented pass criteria. Existing mapping retains these notes in saved case text and structured step notes. These are model instructions, not a deterministic semantic validator or evidence of Jama/JRC approval; cases still need fidelity review and live model validation. Parsing rejects an entire response with missing, unknown or duplicate requirement links instead of assigning the first requirement. Existing requirements/cases, publication behavior and review gates are unchanged.

Workshop single and selected-subset generation compare the same source-data projection before attaching returned cases, including supporting material and recorded answers. Changes to that input during a request invalidate its results; AI analysis, review-editor content and existing cases are not substituted into the generation baseline.

Response examples contain empty content fields rather than instructional placeholder values. Parsing rejects malformed required case/step fields and invalid requirement links, but recognized template phrases and inconsistent incomplete/TBD markers are review warnings, not reasons to discard an otherwise valid response. Warnings are appended to each affected case's notes, preserved in saved case text, and flagged in the generation status for review. The original model text is retained; warnings are not approval and cannot prove that a phrase was copied. The checks do not establish semantic source support or detect every invented operation. Prompts distinguish a source table defining UUT/configuration scope from a system list-import feature. Live fidelity review remains necessary.

### Selected-subset draft delivery

Use **Workshop > Draft Test Case Delivery** for a saved project whose requirements already exist in Jama:

1. Confirm the project's actual AnythingLLM chat and embedding providers are approved for its data. A workspace can override the system-default provider.
2. Choose **Load Requirements**. For a connected Jama project, the app reads its current item hierarchy and displays loaded requirements beneath their containers; checking a container selects all its displayed descendant requirements. Individual requirements can be checked or unchecked, and partially selected containers show an indeterminate checkbox. Requirements absent from the returned hierarchy, local-only requirements, or requirements loaded when Jama is unavailable appear under **Unlocated requirements**; the status explains hierarchy failures. Only requirements already loaded in the workspace are selectable, and the tree does not check whether cases already exist in Jama. Use **Select All** or **Clear Selection** for every loaded requirement. Selection is disabled during generation/publication and invalidates any existing publication preview. Start with one requirement for the live smoke test.
3. Choose **Generate Selected Drafts**. Requests run sequentially; results are saved after each completed requirement. **Cancel Generation** stops the run, retaining saved work. Resume skips requirements already containing local cases; failed requirements can be retried. At the observed 3 minutes 19 seconds per requirement, 50 sequential requests would take roughly 2 hours 46 minutes without retries; this is an estimate, not a deadline guarantee.
4. Review cases in **Requirement Record > Test Case**. Return to delivery and choose **Load Jama Destinations**. This reads the project's Test Case item types, existing compatible destinations with their hierarchy paths, and relationship types. Select the intended Test Case type, existing destination, and requirement-to-case relationship type. No destination is automatically selected or created.
5. Choose **Preview Selected Draft Publication** and review the full case text, project ID, set, item type, and relationship direction. **Publish Previewed Drafts to Jama** is the explicit write confirmation. Names use the local case title without an `[AI DRAFT]` prefix, and descriptions retain traceability and case content without an AI-draft disclaimer. Internal draft/publication tracking is unchanged; Jama workflow status is not automatically set. Previously published cases are not renamed or edited.
6. Verify one new Jama case and its requirement relationship before publishing the larger subset. The service never falls back to the root or retries item creation. IDs are checkpointed before linking, so a failed relationship can resume without recreating a known item. Unknown creation outcomes are blocked from automatic retry: inspect Jama and reconcile before proceeding. Publication stops on its first error.

For OAuth connections, paginated draft discovery and item-type metadata reads refresh the token once after a 401 and retry that GET once. A failed refresh or second 401 is reported with the affected route; write requests are never retried by this mechanism.

Ordinary Jama-imported requirements with generated local cases retain those cases and publication IDs across refresh, just as classified document requirements do. Missing remote requirements with local cases are retained rather than deleting draft work. The batch selection itself is not persisted; reload and reselect to resume.

Draft steps and expected results are published to the Test Case's writable structured Steps field as well as being retained in Description. Preflight requires the selected type to have Jama category `TEST_CASE` and a writable `testCaseSteps` field of type `STEPS`; verification cases are excluded. Required custom fields or relationship rules may reject publication; the reported Jama error must be resolved rather than changing destinations or blindly retrying. This structured write has not yet been live-verified against the target Jama instance.

**Creating destinations:** After loading destinations and selecting a Test Case type, expand **Create a Jama folder or test-case set** and load creation options. Choose a project-tree parent explicitly, folder or set type, name, set key for sets, and any required lookup value. Preview these choices, then explicitly create. The screen supports at most one additional required single-select lookup; it refuses types with other required fields rather than guessing. There is no automatic creation retry or destination fallback. If creation stops with an unconfirmed outcome, inspect Jama before retrying; the screen blocks another creation in that app session. Reload Jama destinations after confirmed creation. Folder/set creation has not yet been live-verified.

Destination discovery and preflight read `childItemType` from the top-level Jama item property, not `fields`. This must match the selected test-case item type before any item is created.

If the project's item-type listing omits a category, destination discovery, folder/set discovery, and Test Case preflight read that type's full metadata before classifying it. They never infer Test Case capability from a name or substitute Verification Cases. Status appears directly below the delivery buttons and distinguishes no accessible Test Case types from no compatible existing destinations; it includes the Jama project ID for checking the saved project association.

The project item-type listing can also omit types already used by project items or accepted by existing sets/folders. Discovery reconciles the listing with item `itemType` and top-level `childItemType` references, then reads full metadata for unlisted types. Preflight accepts an unlisted type only with the same project evidence and verified Test Case metadata; destination compatibility checks still apply and Jama can still reject a write. The schema index includes these referenced types too, recording metadata lookup failures in `Issues`.

**Schema inventory:** **Export Jama Schema Index** in Draft Test Case Delivery uses the existing Jama connection to read the current project's item types, field definitions, referenced picklist options, item IDs and parent links, observed field-value shapes, and organization relationship types. It saves JSON locally and performs no Jama writes. It does not record item field values, but contains internal IDs, schema labels, option names and JSON property names; review and sanitize it before sharing. Unavailable field and picklist metadata is recorded under `Issues`; project-specific relationship rules are not yet indexed. The index is diagnostic only and does not change publication behavior.

**Testing inventory (read-only first milestone):** The same export now follows `testplans?project={id}`, each plan's groups and group-case memberships, each plan's cycles, and each cycle's runs with pagination. `Testing.Nodes` records object IDs, parent associations, item types, source case/version references where available, and whether an assignee is present (not their identity). `Testing.Reads` distinguishes a successfully read empty list from an unavailable/incomplete endpoint; failures also appear in `Issues`. `Testing.ObservedResponseShapes` contains property names and JSON kinds, never plan/group names, descriptions, steps, execution results, or user-directory data. Testing item types are included in field and picklist discovery even when absent from the project's item-type listing. Group membership may reference cases in other projects; plans, cycles, and runs must belong to the requested project.

Large execution histories can take time to export; **Cancel Schema Export** cancels discovery without replacing an existing output file. This inventory does not establish write permissions, installed-version request contracts, eligible assignees, or test-plan-folder placement. Missing data and unverified write capabilities remain explicit limitations; no plan/cycle/run write actions are enabled. Next steps are reviewed local AI plan/group drafts after case generation, explicit plan publication, then separately confirmed cycle/run creation. The directory-tree case destination selector follows that workflow.

### Local AI-assisted test planning

**Structured requirement engineering review:** `Requirement.EngineeringReview` is optional and separate from AI `Analysis`. `RequirementEngineeringReview` holds typed collections of findings, evidence references (including revision/section), and decision items with stable GUIDs, plus intent, category, disposition/rationale, and a proposed verification approach. Findings reference evidence, decisions, and the existing `ClarifyingQuestions` by ID instead of duplicating questions or answers. Question IDs are assigned when legacy records are loaded and become stable across subsequent saves/reloads. Existing projects default to no engineering review; no AI score or empty collection constitutes an evaluation.

Use the pure `RequirementEngineeringReviewService` lifecycle operations: `Start`, `CompleteEvaluation`, `RecordEngineerReview`, and explicit `ReopenForCurrentSource`. Evaluation requires explicitly recorded `EvaluatedAreas`, so an evaluated scope with no findings differs from an unassessed scope. Validation rejects duplicate/empty IDs, dangling/duplicate links, invalid enum values, and resolved findings/decisions without rationale. Open blocking findings and unresolved or deferred blocking decisions prevent the engineer-reviewed state. This is a local review record for the evaluated areas, **not** certification of complete requirements coverage, test-case adequacy, execution readiness, or Jama approval.

`GetState(requirement)` computes NotEvaluated/InProgress/Stale/ChangesNeeded/AwaitingEngineerReview/EngineerReviewed for collection queries. Its frozen, allowlisted JSON source snapshot includes requirement content, provenance, supporting material, verification context, and existing questions/answers/assumptions. Changes to that input make the review stale; AI analysis and generated cases are deliberately excluded. Edits to review findings/evidence/decisions or its disposition invalidate the recorded review fingerprint. Reopening captures the new source and clears evaluation/review stamps while retaining findings and decisions for reassessment. Source snapshots cannot detect an external document revision not recorded locally.

Project JSON saves/reloads and Jama refresh retain these records, including requirements with reviews but no generated cases. Refresh takes current remote content and preserves local review/question identities; changed inputs are reported as stale rather than discarding decisions. The current review export (format 2) includes allowlisted review collections, state, and question IDs, but excludes its internal source snapshot/fingerprint to avoid exporting additional paths or hidden metadata.

**Manual editor:** Open a saved project, then use **Workshop > Engineering Review**:

1. Select a requirement and choose **Load / Start Review**. The editor uses an isolated copy; neither loading nor typing changes the original requirement or saved project. **Save Project** does not capture unsaved review-editor changes. Save them explicitly here or use **Discard Editor Changes** before loading another review.
2. Record intent, category, disposition/rationale, and proposed verification approach in **Review Summary**. Check only the areas actually evaluated. Add identifiable sources in **Evidence**, observations in **Findings**, and decisions or unresolved choices in **Decisions**. Link records and existing clarification questions using checkboxes; no GUID entry is needed. Removing evidence or decisions also removes their incoming links in the editor. **Source and Questions** displays the loaded local inputs and existing answers read-only.
   The summary displays the loaded requirement text and explains that this is an assessment of that requirement's meaning, source support and verifiability, not a document summary or test result. Numbered questions, category/disposition definitions, and clearly labeled examples guide each field. Each evaluated-area checkbox asks a concrete review question: checked means assessed, not passed; unchecked means not assessed, not failed. Findings, Evidence and Decisions include purpose/status guidance. Examples are not inserted into saved records. The displayed requirement text stays tied to the loaded copy until an explicit reopen/reload.
3. Use **Validate Draft** to check record structure/references without saving, or **Save Draft** to persist work without recording a new evaluation or engineer review. **Complete Evaluation and Save** requires explicit evaluated areas and records the evaluation even when blocking gaps remain.
4. Resolve blocking findings and decisions and record the required summary/rationale. Personally review the evaluated scope, check the confirmation, then choose **Record Engineer Review and Save**. Edits reset confirmation; review-content changes invalidate current engineer-reviewed status. This is a local scoped engineering record, not full coverage, test-case approval, execution readiness, or Jama approval.
5. If requirement inputs change, saving is blocked until **Reopen Against Current Source** explicitly captures them. Reopening retains findings/decisions and checked areas for reassessment but clears evaluation/review stamps in the editor; reassess and save explicitly. Project/selection changes and concurrent review edits also prevent saving to the wrong target.

Review saves preserve current cases and saved project metadata. Failed saves report an error without applying new evaluation/review stamps to the original requirement. There is no automatic AI assessment, generation gate, or Jama write in this editor; case generation, publication, and planning behavior are unchanged.

**Engineering review export:** In **Draft Test Case Delivery**, choose **Export Review Package** and save a `.txt` file. This is readable, indented JSON text containing **all current requirements with generated local cases**, independent of checkbox selection; a saved project, Jama connection, and AI provider are not required. It includes current in-memory edits, IDs and requirement-to-case nesting, source document filename/level/section, rationale, verification methods, relationship text, tables/supporting text, recorded assumptions/questions and ATP derivation gaps, case text, legacy step fields, and structured steps/expected results/notes. Package-local review keys distinguish repeated or missing case IDs without repairing them. Counts identify requirements omitted because they have no local cases. Empty fields remain visible; this is evidence for review, not validation or confirmed remote traceability.

The export does not save/change the project, call Jama/AI, or upload anything. It excludes connection settings, local project paths, source attachments, raw AI conversations, user/assignee metadata fields, and plans/runs. Source-document metadata is reduced to filenames, but free-text content is **not automatically anonymized or redacted** and may contain sensitive details. Inspect/sanitize the file and follow organizational policy before sharing or moving it to any drive. Export cannot target the open project or a non-`.txt` file; it replaces an existing text export only after its temporary file has been completely written.

After generating all cases for the intended scope:

1. In **Draft Test Case Delivery**, load requirements and check the requirements to organize. Each scoped requirement must have at least one generated case.
2. Open the top-level **Local Test Planning** tab and choose **Use Checked Requirement Scope**. This takes a snapshot of all cases under those requirements; it does not generate additional cases. Loading a new scope discards unsaved editor changes, not the previously saved draft.
3. Confirm scope generation is complete and the project's AnythingLLM model/provider is approved. Choose **Generate / Replace Local Proposal**. The project's associated workspace is used without a default-workspace fallback. Cases are submitted in batches of at most 12 within a 16,000-character prompt budget, including the evolving plan/group catalog and full source snapshots. Prompt examples use current requested case keys; the initial prompt does not reference nonexistent catalog entries. If an otherwise valid response omits cases, accepted assignments remain in memory and only the missing cases are requested again, using the updated catalog. Responses with unknown/duplicate keys, invalid references, or malformed JSON are rejected in full without changing accepted plans/groups/assignments; a correction request explains the error and repeats the entire still-requested scope. The service never guesses a key mapping or silently drops duplicates/conflicting assignments. Each batch permits at most three model requests total, shared between its initial request, omission completion and invalid-response correction. Status and logs distinguish failures and report requested/missing case keys if recovery is exhausted; raw response bodies are not logged. All requests obey the same prompt budget, scope guards and cancellation. Oversize input is rejected rather than truncated. This budget is not a guarantee of any model's token capacity. No external AI provider is selected by this feature; verify the AnythingLLM workspace's configured provider.
4. A complete valid proposal is saved locally as unreviewed. Review the **Plans**, **Groups**, **Case Assignments**, and **Source Case Snapshot** subtabs. Edit names, objectives, prerequisites, and grouping rationale. Use stable plan/group keys to change membership; source case keys distinguish repeated local case IDs across requirements. Add plans/groups as needed. A case may be reused across plans, but only once within each plan. To exclude a case, leave its group blank and enter a reason. Use **Move Selected Case Up/Down** to set intended case order within groups. Delete unwanted rows with Delete; empty plans/groups and missing/duplicate assignments fail validation.
5. Choose **Validate Draft**, then **Save Reviewed Draft** to persist your review and edits. **Load Saved Planning Draft** restores the saved version after reopening. Ordinary project saves preserve this metadata. Review here is local, not Jama approval.

Generation cancellation, invalid AI JSON/coverage/references, changed requirements/cases, project/association switches, and save failures report explicit errors; canceled or rejected proposals do not replace the previous saved draft. Batches do not checkpoint incomplete proposals. A source change requires reloading the scope and regenerating rather than silently accepting a stale grouping. This feature never modifies source cases, their trace links, existing Jama plans, execution history, or run results. Jama plan publication and cycle/run creation remain disabled pending installed-instance write-contract and placement verification. Live local-model planning validation is still required.

Some Jama installations return 405 for the item-type fields endpoint. The indexer then reads field definitions embedded in the item-type metadata response, including field type, required and read-only flags; inaccessible or missing definitions remain explicit issues.

Checkpoint writes cause `WorkspaceContextService` to reload workspace objects. Draft delivery guards compare the saved project path and Jama/LLM associations, not workspace object references; selected requirement instances must still belong to the mediator.

**Jama refresh on reopen:** Published document requirements match saved records by numeric Jama item ID, not by requirement title or displayed key. A match takes Jama's current requirement fields while preserving the workspace identifiers, structured provenance, and test cases. Unmatched L0/L1 records stay in the workspace, including unpublished drafts. A fresh Jama import without that saved workspace can read provenance in the Jama Description but does not reconstruct structured fields or local test-case links.

### Work-laptop Jama smoke test

Live Jama verification must run on a machine that can reach the Jama instance. In the work-laptop checkout, fetch and switch to the feature branch:

```powershell
git fetch origin
git switch --track origin/feature/r2t2-document-requirements
```

If the branch already exists locally, use `git switch feature/r2t2-document-requirements` followed by `git pull --ff-only`. Open `TestCaseEditorApp.sln` in Visual Studio and run the WPF app with .NET 8 support. Use the work laptop's existing Jama configuration and a designated **non-production Jama project**. No new LLM workspace is needed for this check; use an existing local test case linked to the requirement if one is available.

1. In **Workshop > Requirement Extraction**, choose L0 or L1 and extract a requirement from a synthetic local document. Review it and add it to the workspace. Record its local requirement ID, source details, and the ID of its associated test case.
2. Stage the requirement, select **Preview Jama Publication**, verify the test project ID, then select **Publish to Jama**. Record the Jama item ID and save the workspace.
3. In Jama, verify that the item's **Description** contains the document level and available source details. Rename that same item in Jama.
4. Reopen the same saved workspace and choose **Yes** in **Refresh from Jama**. The prompt is offered for configured Jama-associated workspaces with a prior Jama sync or a requirement linked by numeric Jama item ID, including newly published document requirements. **No** opens cached data without a live refresh. Local timestamps do not determine whether remote edits are available.
5. **Pass:** The updated name appears on exactly one requirement. Its Jama item ID, original local ID, structured source provenance, and linked test case are unchanged.

The app build and 24 focused tests passed locally, including simulated L0 and L1 round trips. Live verification is still pending. When reporting results, include the branch commit, pass/fail outcome, and failing step without sharing credentials or source-document contents.

---

## 🚨 JAMA CONNECT — CRITICAL PROTECTION RULES (May 2026)

> **See `IMPLEMENTATION_NOTES.md` for full root-cause analysis of the May 2026 Jama regression.**

- **Do NOT modify `NewProjectWorkflowViewModel.cs` or `NewProject_MainView.xaml`** without verifying Jama project list still loads (shows "Found N projects").
- **After any snapshot restore**, check `Services/JamaConnectService.cs` OAuth token request uses `FormUrlEncodedContent` with `scope=token_information`. This regression recurs on every rollback.
- **`TestConnectionAsync()` must NOT gate the Browse/load flow.** The Rockwell Collins Jama server returns HTTP 500 on `/rest/v1/projects` (server-side bug), so TestConnection always fails even when OAuth is working.
- **Working baseline commit**: `40c99d4` (March 13, 2026). Run `git diff 40c99d4 HEAD -- MVVM/Domains/NewProject/ViewModels/NewProjectWorkflowViewModel.cs` to spot regressions.

---

## 🚨 TESTCASEGENERATION DOMAIN DEPRECATION (CRITICAL - Jan 2026)

### **TestCaseGeneration Domain is DEPRECATED**
The `TestCaseGeneration` domain was a monolithic "black hole" that caused many problems. It has been broken up into focused, single-responsibility domains:

| **Deprecated Domain** | **Replacement Domains** | **Migration Status** |
|-----------------------|-------------------------|---------------------|
| TestCaseGeneration | Requirements, OpenProject, NewProject, Notification, TestCaseGenerator, TestCaseCreation | 🔄 In Progress |

### **Migration Rules**
1. **DO NOT add new code to TestCaseGeneration** - It is being phased out
2. **Remove dependencies on TestCaseGeneration** - Use proper domain mediators instead
3. **Move code to appropriate domains** based on responsibility:
   - **Requirements operations** → Requirements domain
   - **Project opening** → OpenProject domain  
   - **Project creation** → NewProject domain
   - **Notification/status updates** → Notification domain
   - **Test case generator UI** → TestCaseGenerator domain (menu-specific only)
   - **Test case editing** → TestCaseCreation domain
4. **Delete dead/duplicated/unnecessary code** from TestCaseGeneration after migration
5. **TestCaseGenerator ≠ TestCaseGeneration**: TestCaseGenerator is a proper domain for TestCaseGenerator menu operations only

### **Cross-Domain Communication Pattern**
Instead of depending on TestCaseGenerationEvents, use:
- **Broadcast pattern**: `mediator.BroadcastToAllDomains(event)` - fire-and-forget to all domains
- **Cross-domain subscription** (PREFERRED): `mediator.SubscribeToCrossDomainEvent<EventType>(handler)` - direct subscription with filtered delivery
- **Domain-specific events**: Use for domain-internal communication only

**🎯 Choosing the Right Pattern:**
1. **ViewModels need events from other domains** → Use `SubscribeToCrossDomainEvent<T>()`
2. **Mediator needs to handle domain logic for cross-domain events** → Use `HandleBroadcastNotification` (legacy)
3. **Broadcasting domain** → Use `mediator.BroadcastToAllDomains(event)`

**Example: ViewModel subscribing to cross-domain events**
```csharp
// In ViewModel constructor:
_mediator.SubscribeToCrossDomainEvent<OpenProjectEvents.ProjectOpened>(OnProjectOpened);

// Handler receives event directly - no republishing needed
private void OnProjectOpened(OpenProjectEvents.ProjectOpened e)
{
    var projectId = int.Parse(e.Workspace?.JamaProject ?? "-1");
    // Use event data directly
}
```

---

## 🏛️ DOMAIN TERMINOLOGY (CRITICAL)

**Proper Domain Architecture:**

### **Focused Domains (Current Standard)**
- **Purpose**: Single-responsibility domains for specific functionality
- **Naming**: `{FeatureName}` (e.g., Requirements, OpenProject, Notification)
- **Contains**: Views, ViewModels, Mediators, Events for that specific feature
- **Pattern**: Each domain owns its data and publishes events for cross-domain communication
- **Examples**: Requirements, OpenProject, NewProject, Notification, TestCaseGenerator, TestCaseCreation

### **Menu Item Modes (_Mode suffix)**
- **Purpose**: Handle what displays when specific menu items are clicked
- **Naming**: `{MenuName}_Mode` (e.g., TestCaseGenerator_Mode)
- **Contains**: UI coordination for that menu selection
- **Status**: Lightweight wrappers that delegate to proper domains

---

## 🚨 CRITICAL DOMAIN VIEW RULE

**⚠️ FOR ANY DOMAIN VIEW CREATION**: 
- **Follow Domain View Creation Chain** (see section below) - Missing steps cause build failures
- **Copy patterns from working domains** (Requirements, Dummy, OpenProject)
- **Each domain owns its own views** - No cross-domain view sharing

---

## 🎯 FAIL-FAST ARCHITECTURE PRINCIPLES

| **Principle** | **Implementation** | **Enforcement** |
|---------------|--------------------|-----------------| 
| Constructor injection | All ViewModels require mediator injection | Compile-time failure without mediator |
| Startup validation | Configuration errors caught at startup | Runtime failures prevented |
| Type-safe communication | Domain events strongly typed | Wrong event types can't cross domains |
| Architectural violations | Caught at compile/startup time | Never at runtime |
| Dependency chains | Complete DI chain validation | Missing links cause startup failure |

---

## 🏢 DOMAIN IMPLEMENTATION STATUS

| **Domain** | **Header** | **Main** | **Navigation** | **Status** | **Notes** |
|------------|------------|----------|----------------|------------|-----------|
| Requirements | ✅ | ✅ | ✅ | **Complete** | Handles requirement display and analysis |
| OpenProject | ✅ | ✅ | ✅ | **Complete** | Project opening workflows |
| NewProject | ✅ | ✅ | ✅ | **Complete** | Project creation workflows |
| Notification | ✅ | N/A | N/A | **Complete** | Shared status bar (LLM, requirements count) |
| TestCaseGenerator | ✅ | ✅ | ✅ | **Complete** | Test Case Generator menu operations |
| TestCaseCreation | ✅ | 🔄 | 🔄 | **Partial** | Test case editing (in progress) |
| Dummy | ✅ | ✅ | ✅ | **Complete** | Development blueprint |
| Startup | ✅ | ✅ | ✅ | **Complete** | Initial app state |
| Project | ✅ | 🔄 | 🔄 | **Partial** | Project management operations |
| **TestCaseGeneration** | ⚠️ | ⚠️ | ⚠️ | **⛔ DEPRECATED** | Being phased out - migrate code to proper domains |

**🎯 Pattern**: Each domain is self-contained with its own Mediator, Events, ViewModels, and Views

---

## ⚠️ DOMAIN MIGRATION LESSONS LEARNED

### **Critical Failure Points in TestCaseGeneration Monolith**

**❌ Problems with Monolithic TestCaseGeneration Domain:**
- Too many responsibilities in one domain (requirements, projects, notifications, test cases)
- Complex cross-domain event coordination became unmanageable
- Difficult to maintain and test
- Changes had unpredictable side effects

**✅ Solution: Domain Decomposition**
- Break into focused, single-responsibility domains
- Each domain owns its data and events
- Cross-domain communication via broadcast pattern
- Clear ownership prevents duplicate code
- Incomplete data initialization chains
- Complex cross-domain event coordination

**🔍 Root Causes Identified:**
1. **Event System Fragmentation**: Each domain has separate event namespaces, making cross-domain communication complex
2. **Incomplete ViewModel Copying**: Missed critical initialization logic from source ViewModels
3. **Data Flow Assumptions**: Assumed event subscriptions would be sufficient without verifying complete data chains
4. **Integration Testing Gaps**: No validation of actual requirement data display until runtime

---

## 📋 REQUIREMENTS DOMAIN MIGRATION - DETAILED EXECUTION PLAN

> **Current Status: Jan 16, 2026 - Planning Phase**  
> **Safe Revert Point**: Commit `379e43b` - "SAFE REVERT POINT: Third attempt at Requirements domain refactoring"

### **Phase 1: Deep Source Analysis** 

| Step | Task | Status | Notes |
|------|------|--------|--------|
| 1.1 | Analyze TestCaseGenerator_VM complete property list | ✅ **COMPLETE** | Found: 20+ properties including VisibleChips, Requirements, SelectedRequirement, IsMetaSelected, IsTablesSelected, IsParagraphsSelected, HasTables, HasParagraphs, BulkActionsVisible, and 13 ICommand properties |
| 1.2 | Map TestCaseGenerator_VM data initialization chains | ✅ **COMPLETE** | Key chain: Event → OnRequirementSelected() → _selectedRequirement = value → UpdateVisibleChipsFromRequirement() → VisibleChips populated with chips for all requirement fields |
| 1.3 | Document TestCaseGenerator_VM event subscription patterns | ✅ **COMPLETE** | 3 subscriptions: RequirementSelected, RequirementsCollectionChanged, WorkflowStateChanged with proper cleanup |
| 1.4 | Identify ALL UI binding requirements from views | ✅ **COMPLETE** | Key bindings: IsMetaSelected, IsTablesSelected, IsParagraphsSelected, IsAnalysisSelected, VisibleChipsWithValuesCount, BulkActionsVisible, SelectAllVisibleCommand, ClearAllVisibleCommand, AnalysisVM.*, HasMeta, HasTables, HasParagraphs, HasAnalysis |
| 1.5 | Map cross-domain event dependencies | ✅ **COMPLETE** | Cross-domain consumers use domain-specific events. Use RequirementsEvents for Requirements domain. Use broadcast pattern (`BroadcastToAllDomains`) when multiple domains need to respond. |

### **Phase 2: Complete ViewModel Replication**

| Step | Task | Status | Notes |
|------|------|--------|--------|
| 2.1 | Copy TestCaseGenerator_VM → Requirements_MainViewModel (COMPLETE) | ✅ **COMPLETE** | Copied complete functionality: chip system, event handling, command structure, tab selections, content loading. Build succeeds with 0 errors. |
| 2.2 | Copy TestCaseGenerator_NavigationVM → Requirements_NavigationViewModel (COMPLETE) | 🔲 **Pending** | Include ALL navigation logic |
| 2.3 | Verify ALL XAML bindings have matching ViewModel properties | 🔲 **Pending** | Cross-reference step 1.4 findings |
| 2.4 | Implement complete data initialization chain | 🔲 **Pending** | Copy ALL initialization logic from source |
| 2.5 | Test Requirements ViewModels in isolation (unit tests) | 🔲 **Pending** | Verify data flow before UI integration |

### **Phase 3: All-at-Once Switch**

| Step | Task | Status | Notes |
|------|------|--------|--------|
| 3.1 | Update ViewConfigurationService (ALL Requirements ViewModels) | 🔲 **Pending** | NO hybrid approaches |
| 3.2 | Build and verify zero errors | 🔲 **Pending** | Must succeed before testing |
| 3.3 | Test complete Requirements section functionality | 🔲 **Pending** | Verify actual requirement data display |
| 3.4 | Verify navigation updates headers correctly | 🔲 **Pending** | Test Next/Previous buttons |
| 3.5 | Verify all tabs and chip displays work correctly | 🔲 **Pending** | Test Details, Tables, etc. |

### **Phase 4: Event System Validation**

| Step | Task | Status | Notes |
|------|------|--------|--------|
| 4.1 | Verify RequirementsEvents publish correctly | 🔲 **Pending** | Add debugging logs |
| 4.2 | Test cross-domain communication (if needed) | 🔲 **Pending** | May need dual event publishing |
| 4.3 | Verify all workspace switching works | 🔲 **Pending** | Test from other sections to Requirements |
| 4.4 | Full end-to-end testing | 🔲 **Pending** | Complete user workflow validation |

### **Success Criteria**
- ✅ Requirements section displays actual requirement data (not placeholders)
- ✅ Navigation buttons update main content correctly  
- ✅ All tabs (Details, Tables, Supplemental Info, LLM Analysis) function
- ✅ Header/title updates when navigating between requirements
- ✅ No functional regression from working baseline

### **Failure Protocol**
- 🚨 **Any step failure**: Document specific error and revert to commit `379e43b`
- 🚨 **Any functional regression**: Immediate revert and analysis
- 🚨 **Build failures**: Fix immediately before proceeding

---

## 🏗️ COMPLETE IMPLEMENTATION CHAINS

### **New ViewModel Implementation Chain**
```
📋 New ViewModel Request
│
├── 🎯 **Core ViewModel** (REQUIRED)
│   ├── Create: `/MVVM/Domains/{Domain}/ViewModels/{Domain}_{Purpose}VM.cs`
│   ├── Inherit: `BaseDomainViewModel`
│   ├── Constructor: `(I{Domain}Mediator mediator, ILogger<VM> logger)`
│   └── Register: App.xaml.cs `services.AddTransient<VM>()`
│
├── 🖥️ **View Creation** (REQUIRED FOR DOMAIN UI)
│   ├── **NEVER CREATE CUSTOM VIEWS** - Copy from working domains first
│   ├── Source: Find equivalent in existing domains (Requirements, OpenProject, etc.)
│   ├── ⚠️ **DO NOT USE TestCaseGeneration** - It is DEPRECATED
│   ├── Copy: Both `.xaml` and `.xaml.cs` files to new domain
│   ├── Update: All namespace and class references to new domain
│   ├── Analyze: `grep` copied XAML for ALL property bindings
│   ├── Match: Ensure ViewModel has every property referenced in XAML
│   └── Validate: Build with zero errors before proceeding
│
├── 🔄 **Event Subscriptions** (IF NEEDED)
│   ├── Subscribe: In ViewModel constructor via mediator
│   ├── Handlers: Private methods for event handling
│   └── Cleanup: Unsubscribe in Dispose
│
└── 🎨 **Converters/Resources** (IF NEEDED)
    ├── Create: Converter classes implementing IValueConverter
    ├── Register: App.xaml `<conv:ConverterName x:Key="ConverterKey" />`
    └── Reference: View uses `{StaticResource ConverterKey}`
```

### **Domain View Creation Chain** ⭐ **CRITICAL PATTERN**
```
🏗️ New Domain Views Request
│
├── 🔍 **Source Discovery** (MANDATORY FIRST STEP)
│   ├── Identify: Equivalent views in working domains (Requirements, OpenProject, NewProject, etc.)
│   ├── Pattern: `Requirements_MainView.xaml` → `{Domain}MainView.xaml`
│   ├── Pattern: `Requirements_NavigationView.xaml` → `{Domain}NavigationView.xaml`
│   ├── ⚠️ **NEVER USE TestCaseGeneration** - It is DEPRECATED
│   └── **NEVER**: Create custom views from scratch
│
├── 📋 **File Copying** (EXACT DUPLICATION)
│   ├── Copy: Both `.xaml` and `.xaml.cs` files
│   ├── Rename: To match domain naming convention
│   ├── Update: All namespace declarations
│   ├── Update: All class names and references
│   └── Clean: Remove any domain-specific event handlers
│
├── 🔍 **Property Analysis** (PREVENT BUILD FAILURES)
│   ├── Command: `grep -r "Binding.*}" {copied}.xaml`
│   ├── Extract: ALL property names referenced in XAML
│   ├── List: Every binding, including UI-specific properties
│   └── Document: Required properties for ViewModel
│
├── 🎯 **ViewModel Creation** (COMPLETE PROPERTY MATCHING)
│   ├── Inherit: `BaseDomainViewModel`
│   ├── Add: ALL properties found in XAML analysis
│   ├── Include: UI-specific properties (RequirementsDropdown, etc.)
│   ├── Constructor: `(I{Domain}Mediator mediator, ILogger<VM> logger)`
│   └── Initialize: Any complex properties in constructor
│
├── 🔗 **Registration Chain** (COMPLETE 4-STEP PROCESS)
│   ├── DI: `App.xaml.cs` - `services.AddTransient<ViewModel>()`
│   ├── DataTemplate: `MainWindow.xaml` - ViewModel to View mapping
│   ├── ViewConfig: `ViewConfigurationService` - include in workspace method
│   └── Using: Add all required namespace references
│
└── ✅ **Validation** (ZERO-TOLERANCE)
    ├── Build: Must succeed with 0 errors
    ├── Properties: All XAML bindings have matching ViewModel properties
    ├── Navigation: Test workspace switching renders correctly
    └── Clean: No duplicate or backup files exist
```

### **Cross-Domain Communication Chain**
```
🌐 Cross-Domain Communication Request
│
├── 🔍 **Choose Pattern** (MANDATORY FIRST STEP)
│   ├── ViewModel needs event from other domain? → SubscribeToCrossDomainEvent<T>()
│   ├── Mediator needs to handle cross-domain logic? → HandleBroadcastNotification (legacy)
│   └── Broadcasting an event? → BroadcastToAllDomains<T>()
│
├── 📡 **Broadcasting Domain** (Source)
│   ├── Method: `mediator.BroadcastToAllDomains(new EventName { ... })`
│   ├── Event: Create event class with required data
│   └── Timing: Broadcast after state change complete
│
├── 👂 **Receiving ViewModel** (Direct Subscription - PREFERRED)
│   ├── Subscribe: `_mediator.SubscribeToCrossDomainEvent<OtherDomain.Events.EventName>(handler)`
│   ├── Handler: Receives event directly with full type safety
│   ├── Processing: Update ViewModel state based on event
│   └── ✅ **NO republishing needed** - event delivered directly
│
└── 👂 **Receiving Mediator** (Legacy HandleBroadcastNotification)
    ├── Handler: Add to `HandleBroadcastNotification` method (if/else chain)
    ├── Processing: Update domain state based on event
    ├── UI Updates: Trigger local events for ViewModels (if needed)
    └── ⚠️ **NOTE**: Only use for domain-level logic, ViewModels should use SubscribeToCrossDomainEvent
```

**📝 Implementation Checklist:**
- [ ] **Broadcasting Domain**: Call `BroadcastToAllDomains<EventType>(event)`
- [ ] **Receiving ViewModel**: Use `SubscribeToCrossDomainEvent<EventType>(handler)` (preferred)
- [ ] **Receiving Mediator**: Add case to `HandleBroadcastNotification` (only for domain logic)
- [ ] **NO duplicate events** - Subscribe to original event, don't republish
- [ ] **NO manual translation** - Use event data directly

### **Complete New Domain Chain**
```
🏢 New Domain Request
│
├── 📁 **Folder Structure**
│   ├── `/MVVM/Domains/{DomainName}/`
│   ├── `/Mediators/`, `/ViewModels/`, `/Views/`, `/Events/`, `/Services/`
│   └── Follow existing domain patterns
│
├── 🧠 **Mediator Setup**
│   ├── Interface: `I{Domain}Mediator`
│   ├── Implementation: `{Domain}Mediator : BaseDomainMediator<{Domain}Events>`
│   ├── Events: `{Domain}Events` static class with event classes
│   └── Register: App.xaml.cs DI registration
│
├── 🔗 **Integration Points**
│   ├── Domain Coordinator: Register in App.xaml.cs startup
│   ├── Side Menu: Add menu item with navigation command
│   ├── View Configuration: Add to ViewConfigurationService
│   └── Workspace Assignment: Handle in MainViewModel
│
└── 🧪 **Validation**
    ├── Build: Ensure clean compilation
    ├── Navigation: Test side menu → domain switch
    ├── Events: Test domain-specific events work
    └── Cross-Domain: Test broadcasts work
```

---

## 🔍 DEPENDENCY DISCOVERY MAP

### **Find Required Dependencies By Component Type**

| **Component** | **Search Pattern** | **Dependencies to Copy** |
|---------------|-------------------|-------------------------|
| **New ViewModel** | `grep -r "BaseDomainViewModel" --include="*.cs"` | Constructor pattern + mediator injection + logger |
| **New View** | `grep -r "DataTemplate" App.xaml` | ResourceDictionary registration + x:Key pattern |
| **New Converter** | `grep -r "IValueConverter" --include="*.cs"` | App.xaml registration + StaticResource usage |
| **New Domain Event** | `find . -name "*Events.cs" -path "*/Domains/*"` | Event class structure + property patterns |
| **Cross-Domain Communication** | `grep -r "HandleBroadcastNotification" --include="*.cs"` | Broadcast handling patterns + event types |
| **New Mediator** | `grep -r "BaseDomainMediator" --include="*.cs"` | Constructor dependencies + registration pattern |
| **Domain View Creation** | `find . -name "*_VM.cs" -path "*/Requirements/*"` | Authentic view source + ViewModel properties + DataTemplate mapping |
| **Workspace Navigation** | `grep -r "NavigationView" --include="*.xaml"` | Navigation controls + dropdown properties + event handlers |

### **Critical Registration Points**

| **Registration Location** | **What Gets Registered** | **Validation Method** |
|--------------------------|-------------------------|----------------------|
| **App.xaml.cs DI** | ViewModels, Mediators, Services | Build fails if missing dependencies |
| **App.xaml Resources** | Converters, Global styles | Runtime fails if StaticResource missing |
| **App.xaml ResourceDictionary** | DataTemplates for Views | Views don't render if missing |
| **MainWindow.xaml DataTemplates** | ViewModel-to-View mapping | Workspace content fails to render if missing |
| **ViewConfigurationService** | Workspace ViewModel assignments | Navigation fails if ViewModels not included |
| **Domain Coordinator** | Domain mediators for cross-communication | Cross-domain events fail if not registered |

---

## 🔗 IMPLEMENTATION GUIDES

### **Configurable Workspace Architecture**
📋 **Implementation Guide**: [`CONFIGURABLE_WORKSPACE_IMPLEMENTATION_PLAN.md`](CONFIGURABLE_WORKSPACE_IMPLEMENTATION_PLAN.md)

**Complete roadmap for flexible, configuration-driven workspace management:**
- ✅ **Phase 1-4 Implementation**: Step-by-step migration strategy  
- ✅ **Legacy Removal Timeline**: Safe deprecation and cleanup process
- ✅ **Configuration Examples**: Default, tablet, embedded modes
- ✅ **Future-Proof Architecture**: Support for any workspace sharing pattern

**Use this for**: Project domain modernization, multi-mode applications, flexible UI architectures

---

## 🧭 EVENT TAXONOMY (Required)

| **Event Type** | **Purpose** | **Response** | **Example** |
|----------------|-------------|--------------|-------------|
| Notifications | Fire-and-forget facts | None expected | `RequirementImported`, `TestCasesGenerated` |
| Requests | Actions requiring result | Must include CorrelationId | `GenerateTestCasesRequest → Result` |
| Commands | Domain intent to act | UI-agnostic action | `StartImport`, `BeginValidation` |

**FORBIDDEN EVENT CONTENT** ❌:
- View/control names, XAML references
- UI element identifiers, selection indices  
- Navigation instructions ("open", "select", "focus")
- Scroll positions, coordinates, dialog instructions

**Litmus Test**: If message only makes sense knowing the XAML → NOT a domain event

---

## ⚠️ CRITICAL COMPLETION CHECKPOINTS

### **Before Committing Any Implementation**

#### ✅ **ViewModel Implementation Checklist**
- [ ] **Found working example** (`grep` for similar ViewModel in same domain)
- [ ] **Copied using statements** (EXACT imports from working example)
- [ ] **Verified event structures** (read event class definitions before writing handlers)
- [ ] **Checked working example's DI registration** (search App.xaml.cs pattern)
- [ ] ViewModel created in correct domain folder
- [ ] Inherits from `BaseDomainViewModel`
- [ ] Constructor takes `I{Domain}Mediator` and `ILogger<VM>`
- [ ] Registered in App.xaml.cs with `AddTransient<VM>()`
- [ ] DataTemplate created for ViewModel type
- [ ] DataTemplate registered in ResourceDictionary  
- [ ] **DataTemplate maps to CORRECT view** (`grep -A1 "DataType.*YourViewModel" MainWindow.xaml` → verify view matches domain)
- [ ] App.xaml includes ResourceDictionary (if new file)
- [ ] **No factory methods exist** (`grep -r "CreateYourVM\|new YourVM"` returns no results)
- [ ] **No direct instantiation** (all creation goes through DI container)
- [ ] Build succeeds without errors
- [ ] View renders when ViewModel is assigned

#### ✅ **Cross-Domain Communication Checklist**
- [ ] Searched for existing `HandleBroadcastNotification` implementations
- [ ] Verified functionality doesn't already exist
- [ ] Event class created with all required data
- [ ] Broadcasting domain calls `BroadcastToAllDomains(event)`
- [ ] Receiving domain handles in `HandleBroadcastNotification`
- [ ] Local domain events triggered for ViewModels
- [ ] End-to-end functionality tested
- [ ] No direct domain-to-domain dependencies created

#### ✅ **New Converter/Resource Checklist**
- [ ] Converter class implements IValueConverter properly
- [ ] Converter registered in App.xaml Application.Resources
- [ ] x:Key matches StaticResource references in views
- [ ] ConvertBack implemented if two-way binding needed
- [ ] Error handling for null/invalid values
- [ ] Design-time support added

---

## 🚨 IMMEDIATE PATTERN MATCHING

### **State Management Quick Lookup**
| **I need to...** | **Domain Owner** | **Implementation Pattern** | **Event Flow** |
|-------------------|------------------|----------------------------|----------------|
| Update dirty state | Domain-specific | `mediator.IsDirty = value` | `WorkflowStateChanged` → ViewModels update |
| Show save button | UI reflects state | ViewModel binds to mediator state | No direct action needed |
| Save project | Any ViewModel can trigger | `SaveCommand` → `workspaceMediator.Save()` → `mediator.IsDirty = false` | Local domain update |
| Handle analysis results | Domain-specific | `mediator.IsDirty = true` (data changed) | `WorkflowStateChanged` → UI updates |
| Navigation state | Domain-specific | `mediator.CurrentView = X` | Intra-domain event |

### **Workspace Coordination Quick Lookup**
| **I need to...** | **Coordinator** | **Implementation Pattern** | **Communication** |
|-------------------|------------------|----------------------------|-------------------|
| Switch domains (main menu) | ViewAreaCoordinator | `SetAllWorkspaces(config)` | Coordinated 5-workspace switch |

---

## 🚨 INCOMPLETE IMPLEMENTATION WARNING SIGNS

### **Red Flags That Indicate Missing Dependencies**

| **Symptom** | **Usually Missing** | **Find Complete Example** |
|-------------|--------------------|-----------------------|
| ViewModel assigned but view blank | DataTemplate registration | `grep -r "DataTemplate.*VM" App.xaml` |
| **DataItem=null binding errors** | **Wrong view in DataTemplate** | `grep -A1 "DataType.*YourViewModel" MainWindow.xaml` |
| StaticResource not found error | Resource not in App.xaml | `grep -r "StaticResource.*ResourceName"` |
| Cross-domain events not firing | HandleBroadcastNotification missing | `grep -r "HandleBroadcastNotification" --include="*.cs"` |
| Converter not found | App.xaml converter registration | `grep -r "x:Key.*ConverterName" App.xaml` |
| Navigation doesn't work | ViewAreaCoordinator setup missing | Search existing navigation patterns |
| Build fails with DI errors | Service registration missing | Check App.xaml.cs service registration |

### **Completion Verification Commands**
```bash
# Verify ViewModel registration
grep -r "AddTransient.*YourViewModel" App.xaml.cs

# Verify DataTemplate exists  
grep -r "DataType.*YourViewModel" App.xaml

# Verify DataTemplate maps to CORRECT view (prevents DataItem=null errors)
grep -A1 "DataType.*YourViewModel" MainWindow.xaml

# Verify converter registration
grep -r "YourConverter.*x:Key" App.xaml  

# Verify event handling exists
grep -r "HandleBroadcastNotification" --include="*.cs" -A 10 -B 2

# Verify complete build
dotnet build --verbosity minimal
```

---

## 🗺️ DOMAIN INTERACTION MAP

```
┌─────────────────┐    ┌─────────────────┐    ┌─────────────────┐
│   Requirements  │    │    OpenProject  │    │    NewProject   │
│                 │    │                 │    │                 │
│ • Requirements  │    │ • Open Project  │    │ • Create Project│
│   Display/Edit  │────│ • Load Files    │────│ • Initialization│
│ • Navigation    │    │ • Import        │    │                 │
│                 │    │                 │    │                 │
└─────────────────┘    └─────────────────┘    └─────────────────┘
         │                       │                       │
         └───────────────────────┼───────────────────────┘
                                 │
┌─────────────────┐    ┌─────────────────┐    ┌─────────────────┐
│ TestCaseGenerator│    │ TestCaseCreation │    │   Notification  │
│                 │    │                 │    │                 │
│ • Generation    │    │ • Test Editing  │    │ • Status Bar    │
│   Workflow      │────│ • Validation    │────│ • Progress      │
│ • Analysis      │    │ • Export        │    │ • Alerts        │
│                 │    │                 │    │                 │
└─────────────────┘    └─────────────────┘    └─────────────────┘
         │                       │                       │
         └───────────────────────┼───────────────────────┘
                                 │
                    ┌─────────────────┐
                    │  TestFlow       │
                    │                 │
                    │ • Flow Diagrams │
                    │ • Validation    │
                    │ • Visualization │
                    └─────────────────┘
```

### **Cross-Domain Event Flows**
- **ProjectCreated**: NewProject → Notification, Requirements, All Domains (via broadcast)
- **ProjectOpened**: OpenProject → Notification, Requirements, All Domains (via broadcast)  
- **TestCasesGenerated**: TestCaseGenerator → TestCaseCreation
- **ValidationRequest**: Any Domain → TestFlow

---

## 💡 USAGE PATTERNS

### **For New Feature Implementation**
1. **Find Similar Component**: Use discovery map to find working example
2. **Trace Complete Chain**: Follow dependency graph for that component type  
3. **Copy All Dependencies**: Don't just copy the main file, copy ALL registrations
4. **Validate Each Step**: Check each registration point works
5. **Test End-to-End**: Ensure complete functionality before commit

### **For Debugging Issues**  
1. **Identify Component Type**: ViewModel, View, Event, etc.
2. **Check Completion Points**: Use checklists to find missing pieces
3. **Compare with Working Example**: Find similar working implementation
4. **Trace Registration Chain**: Verify each dependency link works
5. **Validate Fix**: Test complete functionality

---

## 🎯 DOMAIN OWNERSHIP TABLE

| **Concept** | **Owner Domain** | **How Others Access** |
|-------------|------------------|----------------------|
| Dirty State | Domain-specific (each domain owns its own) | Listen to broadcasts |
| Current Requirement | Requirements | Request via coordinator |
| Save Operation | WorkspaceManagement | Any domain can trigger |
| Analysis State | TestCaseGenerator | Internal domain concern |
| Project Info | OpenProject/NewProject | Broadcast on changes |
| UI Feedback | Domain that triggered action | Use `IDomainUICoordinator` |

---

## ⚡ COMMON SCENARIOS - EXACT IMPLEMENTATIONS

### **Scenario: After Analysis, Update Save Icon**
1. `RequirementAnalysisService` completes analysis
2. Domain mediator `.IsDirty = true`
3. Mediator publishes `WorkflowStateChanged`
4. `HeaderVM` receives event, updates `IsDirty` property
5. UI automatically updates via binding

### **Scenario: User Clicks Save Button**
1. HeaderVM `SaveCommand` executed
2. Command calls `workspaceMediator.SaveProjectAsync()`  
3. After success: Domain mediator `.IsDirty = false`
4. Mediator publishes `WorkflowStateChanged`
5. HeaderVM updates, save icon changes

### **Scenario: Load New Project**
1. OpenProject domain loads project
2. Broadcasts `ProjectOpened` to all domains via `BroadcastToAllDomains`
3. Notification domain receives broadcast, updates requirements count
4. Requirements domain receives broadcast, loads requirements
5. All ViewModels update accordingly

### **Scenario: User Selects "Test Case Generator" from Side Menu**
1. Side menu calls `viewAreaCoordinator.SetAllWorkspaces("TestCaseGenerator")`
2. ViewAreaCoordinator calls `testCaseMediator.UpdateWorkspaces()`
3. TestCaseGenerator mediator creates/updates its workspace ViewModels
4. MainViewModel.HeaderWorkspace = headerVM, MainWorkspace = analysisVM, TitleWorkspace = titleVM, etc.
5. UI automatically reflects new workspaces

### **Scenario: Cross-Workspace Update (Requirement Selected)**
1. User clicks requirement in NavigationWorkspace
2. NavigationVM calls `mediator.PublishEvent(RequirementSelected)`
3. Multiple ViewModels in SAME domain listen: HeaderVM, AnalysisVM
4. Each updates its own display based on selected requirement

---

## 🔍 IMPLEMENTATION DISCOVERY PATTERNS

### **MANDATORY First Step: Find Working Example**
```csharp
// Step 1: Find existing working ViewModel in PROPER domain (NOT TestCaseGeneration)
// Search: grep -r "Requirements.*VM" --include="*.cs" path="*/Requirements/*"
// Found: Requirements_MainViewModel.cs

// Step 2: Copy EXACT using statements first
using System;
using TestCaseEditorApp.MVVM.Domains.Requirements.Mediators;
using TestCaseEditorApp.MVVM.Events; // <- CRITICAL: Copy all imports from working example

// Step 3: Copy EXACT constructor pattern 
public MyNew_ViewModel(IRequirementsMediator mediator, ILogger<MyNew_ViewModel> logger) 
    : base(mediator, logger)
{
    // Step 4: Copy EXACT event subscription pattern
    _mediator.Subscribe<RequirementsEvents.RequirementSelected>(OnRequirementSelected);
}

// Step 5: Check ACTUAL event structure before writing handlers
// Read the event class definition, don't assume properties exist
private void OnRequirementSelected(RequirementsEvents.RequirementSelected e)
{
    // Copy property access pattern from working example
}

// Step 6: Place methods inside main class, NOT in nested static classes
// Check file structure before adding methods
```

**🎯 Preventive Pattern**: Copy **ALL** aspects (imports, signatures, placement) from working example before modifying anything.

### **Complete "Questions First" Checklist**
```
🤔 Before writing any code:

1. FIND: Which existing ViewModel (in PROPER domain) is most similar?
   └── Copy its using statements EXACTLY
   └── ⚠️ DO NOT use TestCaseGeneration as source - it is DEPRECATED

2. EXAMINE: What events does the working example use?
   └── Read the actual event class definitions

3. CHECK: Where are the working example's methods placed?
   └── Verify main class vs nested class context

4. VERIFY: How does the factory call the working example?
   └── Copy parameter order and types EXACTLY

5. VALIDATE: What DI registrations does the working example have?
   └── grep App.xaml.cs for AddTransient pattern

6. CONFIRM: Does working example have factory methods?
   └── grep for Create methods - if none exist, don't add them
```

### **Implementation Decision Tree**
```
🤔 I need to implement [FEATURE]

├── Does existing HandleBroadcastNotification cover this?
│   └── ✅ Add logic there, don't create new subscriptions
│
├── Do existing events already fire for this scenario?
│   └── ✅ Subscribe to existing events, don't create new ones
│
├── Is there similar functionality elsewhere?
│   └── ✅ Follow same pattern, don't invent new architecture
│
└── Is this truly new functionality?
    └── ✅ Follow templates, but audit dependencies first
```

### **Anti-Pattern: Overcomplication Detection**
```
🚨 STOP if implementation involves:

├── IViewAreaCoordinator injection → Use existing broadcast mechanism
├── Factory constructor changes → Check if broadcasts already handle this
├── Manual event republishing → Use SubscribeToCrossDomainEvent instead
├── Duplicate event definitions across domains → Subscribe to original event
├── New cross-domain subscriptions → Use SubscribeToCrossDomainEvent (CHANGED - now supported)
├── Complex dependency chains → Look for simpler existing patterns
└── "But the guidelines say..." → Guidelines show patterns, not requirements
```

**🎯 Golden Rule**: 
> If implementation feels complex, step back and audit what already exists.
> 90% of the time, existing patterns already handle the requirement.

**❌ DEPRECATED Anti-Pattern: Manual Event Republishing**
```csharp
// WRONG: Receiving cross-domain event and republishing as local event
public void HandleBroadcastNotification<T>(T notification)
{
    if (notification is OpenProjectEvents.ProjectOpened opened)
    {
        // ❌ DON'T DO THIS - creates duplicate event definitions
        var localEvent = new RequirementsEvents.ProjectContextChanged
        {
            ProjectId = ...,
            ProjectName = ...
        };
        PublishEvent(localEvent);
    }
}
```

**✅ CORRECT: Direct Cross-Domain Subscription**
```csharp
// RIGHT: ViewModels subscribe directly to cross-domain events
public MyViewModel(IMediator mediator)
{
    _mediator = mediator;
    // ✅ Subscribe directly - no republishing needed
    _mediator.SubscribeToCrossDomainEvent<OpenProjectEvents.ProjectOpened>(OnProjectOpened);
}

private void OnProjectOpened(OpenProjectEvents.ProjectOpened e)
{
    // Use event data directly - no translation layer needed
    var projectId = int.Parse(e.Workspace?.JamaProject ?? "-1");
}
```

---

## 🔧 XAML/WPF TROUBLESHOOTING PATTERNS

### **"View Not Showing" Debug Sequence**
```
🚪 ViewModel assigned but view blank?

├── 🔍 Check DataTemplate exists
│   └── grep -r "DataTemplate.*YourVM" App.xaml
│
├── 🔍 Check ResourceDictionary registered  
│   └── App.xaml: <ResourceDictionary Source="/Your/Path" />
│
├── 🔍 Check ViewModel inheritance
│   └── Must inherit from BaseDomainViewModel
│
└── 🔍 Check mediator injection
    └── Constructor: (I{Domain}Mediator mediator, ILogger<VM> logger)
```

### **"StaticResource Not Found" Debug Sequence**
```
🚪 {StaticResource ConverterName} fails?

├── 🔍 Check converter registration
│   └── App.xaml: <conv:ConverterName x:Key="ConverterKey" />
│
├── 🔍 Check namespace declaration
│   └── xmlns:conv="clr-namespace:YourApp.Converters"
│
└── 🔍 Check key name exact match
    └── StaticResource name must match x:Key exactly
```

### **Required XAML Patterns**
- Use StaticResource for ALL styling (never inline styles)
- Follow `{DomainName}_{Purpose}View.xaml` naming convention
- Include design-time DataContext for intellisense
- Register converters in App.xaml before use

---

## 🚨 MIGRATION LESSONS (Hard-Won Knowledge)

### **What Fails: Mixed Architecture Patterns**
| **❌ NEVER DO** | **Why It Fails** | **✅ DO INSTEAD** |
|------------------|-------------------|--------------------| 
| Keep legacy + new code | Confusion about correct pattern | Full architectural commitment |
| Gradual/systematic migration | Hybrid communication breaks | Complete pattern implementation |
| Side-by-side implementation | Maintaining two systems | Delete legacy completely |

### **Migration Success Pattern**
1. **Understand architecture fully** → Study domain mediator patterns
2. **Implement completely** → Don't preserve legacy  
3. **Follow DI chains end-to-end** → MainViewModel → ViewModelFactory → Domain ViewModels
4. **Test cross-domain early** → BroadcastToAllDomains, UI thread marshaling
5. **Delete legacy completely** → No mixed patterns

---

## 📚 DOMAIN VIEW CREATION LESSONS (Requirements Implementation)

**❌ Critical Mistakes to Avoid:**

### **Fabricated vs Authentic Views**
- **Problem**: Creating custom views from scratch instead of copying existing working patterns
- **Symptom**: Views that look different or have missing functionality compared to source domain
- **Solution**: Always copy authentic views from **working proper domains** (Requirements, OpenProject, etc.)
- **Pattern**: `Requirements_MainView.xaml` → `{NewDomain}MainView.xaml`
- ⚠️ **DO NOT USE TestCaseGeneration** - It is DEPRECATED

### **ViewModel Property Mismatches**
- **Problem**: Copied XAML expects properties that don't exist in new ViewModel
- **Symptom**: Build errors like 'RequirementsDropdown' does not contain definition
- **Solution**: Copy ALL properties referenced by XAML, including UI-specific ones like dropdown controls
- **Validation**: `grep` copied XAML for property bindings and ensure ViewModel has matching properties

### **Incomplete DI Registration Chain**
- **Problem**: Missing any link in the registration chain causes runtime failures
- **Required Chain**: 
  1. ViewModel DI registration in `App.xaml.cs`
  2. DataTemplate mapping in `MainWindow.xaml` 
  3. ViewConfigurationService parameter addition
  4. Using statements for all referenced types
- **Validation**: Build must succeed with zero errors before testing

### **Code-Behind Reference Stale Types**
- **Problem**: `.xaml.cs` files still reference old ViewModel types after copying
- **Symptom**: Build errors about missing type references
- **Solution**: Update ALL type references in code-behind to match new ViewModel names
- **Pattern**: `OldDomain_NavigationVM` → `NewDomain_NavigationViewModel`

### **Duplicate File Conflicts**
- **Problem**: Multiple versions of same file causing build conflicts
- **Symptom**: CS0102 errors about duplicate definitions
- **Solution**: Clean up ALL duplicate/backup files before building
- **Prevention**: Use git commits instead of backup files

**✅ Proven Success Pattern:**
1. **Copy Authentic Views**: Use working proper domains (Requirements, OpenProject, etc.) as source
2. **Match ALL Properties**: Ensure ViewModel has every property referenced in XAML
3. **Complete Registration Chain**: DI → DataTemplate → ViewConfiguration → Using statements
4. **Update All References**: Code-behind, namespaces, class names
5. **Clean Build Validation**: Zero errors required before testing UI
6. **Single File Policy**: Delete duplicates immediately
7. ⚠️ **NEVER use TestCaseGeneration as source** - It is DEPRECATED

**🎯 Key Insight**: Domain views are NOT custom implementations - they are architectural copies with updated references

---

## 🚀 QUICK START CHECKLIST

### **Before ANY Implementation**
- [ ] **Find Similar**: `grep` for similar existing functionality first
- [ ] **Trace Dependencies**: Follow complete implementation chain  
- [ ] **Check Broadcasts**: Does HandleBroadcastNotification already handle this?
- [ ] **Validate Complexity**: If complex, look for simpler existing patterns
- [ ] **FOR DOMAIN VIEWS**: Use proper domains (Requirements, OpenProject, etc.) - NOT TestCaseGeneration

### **For New ViewModel**
- [ ] Inherit from `BaseDomainViewModel`
- [ ] Constructor: `(I{Domain}Mediator mediator, ILogger<VM> logger)`
- [ ] Register in App.xaml.cs: `services.AddTransient<VM>()`
- [ ] Create DataTemplate with correct DataType
- [ ] Add ResourceDictionary to App.xaml if new file

### **For Domain View Creation (FOLLOW CHAIN ABOVE)**
- [ ] **Find Source**: Identify proper domain equivalent view (NOT TestCaseGeneration)
- [ ] **Copy Files**: Both .xaml and .xaml.cs to new domain
- [ ] **Analyze XAML**: `grep` for ALL property bindings before creating ViewModel
- [ ] **Match Properties**: Ensure ViewModel has every property referenced in XAML
- [ ] **Complete Chain**: DI → DataTemplate → ViewConfig → Using statements
- [ ] **Validate Build**: Zero errors required before testing UI

### **For Cross-Domain Communication**
- [ ] Search for existing `HandleBroadcastNotification` patterns
- [ ] Use `BroadcastToAllDomains()` from sending domain
- [ ] Add handler in receiving domain's `HandleBroadcastNotification`
- [ ] Test end-to-end event flow

### **For UI Issues**
- [ ] Check DataTemplate registration first
- [ ] Verify StaticResource keys match registrations
- [ ] Ensure proper ViewModel inheritance
- [ ] Validate converter registration in App.xaml

### **For Domain View Creation (NEW)**
- [ ] **Copy Authentic Views**: Use proper domains (Requirements, OpenProject, etc.) as source - NOT TestCaseGeneration
- [ ] **Identify ALL Properties**: `grep` XAML for all property bindings before creating ViewModel
- [ ] **Match Property Types**: Ensure ViewModel properties match exact types expected by XAML
- [ ] **Complete DI Chain**: ViewModel registration → DataTemplate → ViewConfiguration → Using statements
- [ ] **Update All References**: Code-behind, namespaces, class names in all copied files  
- [ ] **Clean Duplicates**: Remove any backup/duplicate files before building
- [ ] **Validate Build**: Achieve zero build errors before testing UI functionality
- [ ] **Test Navigation**: Verify workspace switching renders all three areas correctly

---

## 💡 LESSON LEARNED - Save Icon Case Study

**❌ What We Did Wrong Initially:**
- Modified multiple ViewModels to directly track save state
- Created complex cross-ViewModel dependencies
- Mixed UI logic with domain state management

**✅ Correct Pattern That Works:**
1. **Single Source of Truth**: Domain mediator owns IsDirty state
2. **Event-Driven Updates**: Mediator broadcasts WorkflowStateChanged
3. **Reactive ViewModels**: HeaderVM simply reflects mediator state
4. **Clear Ownership**: WorkspaceManagement handles save operations

**🎯 Key Insight**: State flows in one direction: Domain → Events → ViewModels → UI

---

## 🎨 UI/VIEW PATTERNS (Required)

### **Template: Clean Domain View**
```xaml
<UserControl x:Class="TestCaseEditorApp.MVVM.Domains.{DomainName}.Views.{DomainName}_{Purpose}View"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
             xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
             xmlns:vm="clr-namespace:TestCaseEditorApp.MVVM.Domains.{DomainName}.ViewModels"
             mc:Ignorable="d"
             d:DesignHeight="600" d:DesignWidth="800"
             d:DataContext="{d:DesignInstance Type=vm:{DomainName}_{Purpose}VM}"
             Background="{StaticResource Brush.Background.Menu}">
    
    <Grid Margin="20">
        <Border Background="{StaticResource MenuBackground}"
                BorderBrush="{StaticResource CardBorderBrush}"
                BorderThickness="1"
                CornerRadius="8"
                Padding="16">
            <ScrollViewer VerticalScrollBarVisibility="Auto">
                <ScrollViewer.Resources>
                    <Style TargetType="ScrollBar" BasedOn="{StaticResource CustomScrollBarStyle}"/>
                </ScrollViewer.Resources>
                
                <!-- Your content here -->
                
            </ScrollViewer>
        </Border>
    </Grid>
</UserControl>
```

### **Style Consistency Rules**
1. **NEVER create inline styles** - use StaticResource only
2. **Follow existing naming patterns** - check `/Resources/` and `/Styles/` folders
3. **Maintain visual consistency** - views should look cohesive across domains
4. **Use design-time DataContext** - helps with XAML intellisense
5. **Include proper namespaces** - domain-specific ViewModel namespaces

### **Common Style Resources**
```xaml
<!-- Backgrounds -->
{StaticResource Brush.Background.Menu}
{StaticResource MenuBackground}
{StaticResource CardBackground}

<!-- Borders & Brushes -->
{StaticResource CardBorderBrush}
{StaticResource MenuBorderBrush}

<!-- Text & Foreground -->
{StaticResource MenuForeground}
{StaticResource CardForeground}
{StaticResource Text.Body}

<!-- Control Styles -->
{StaticResource MenuPopupTextBoxStyle}
{StaticResource CustomScrollBarStyle}
{StaticResource Button.Primary}
{StaticResource Button.Secondary}
```

---

## ✅ FINAL VALIDATION COMMANDS

```bash
# Verify complete implementation
dotnet build --verbosity minimal

# Check all registrations
grep -r "AddTransient.*ViewModel" App.xaml.cs
grep -r "DataTemplate" App.xaml
grep -r "HandleBroadcastNotification" --include="*.cs"

# Validate architectural compliance  
grep -r "BaseDomainViewModel" --include="*.cs"
grep -r "new.*Service" --include="*.cs" | grep -v "Test"  # Should find minimal results
```

**🎯 This guide transforms architectural review from subjective assessment to systematic validation with concrete checklists and discovery commands!**

---

## 🎯 "QUESTIONS FIRST, CODE SECOND" METHODOLOGY 

### **Critical Development Sequence**

**❌ Traditional Approach**: Jump to implementation → Hit issues → Debug and rework → Learn lessons too late

**✅ "Post-Mortem Driven Development"**:
1. **🔍 Analyze Existing Code**: Find solutions to similar problems, identify working vs problematic patterns
2. **🎓 Lessons Learned Q&A**: What worked well? What caused problems? How can this break? 
3. **🛠️ Plan Implementation**: Extend successful patterns, avoid problematic ones, clear priorities
4. **💻 Code with Confidence**: Armed with insights, following proven patterns, avoiding known pitfalls

### **Pre-Implementation Q&A Framework**

**Always Use Q&A For**:
- ✅ Cross-domain features (save, export, validation)
- ✅ New architectural patterns (edit services, validation layers)  
- ✅ LLM integration features (external data sources)
- ✅ Data persistence changes (file formats, storage patterns)
- ✅ **COMPLETE: IWorkspaceContext service** - Centralized workspace access eliminates service locator anti-patterns

**Optional For**:
- 🤔 Simple UI-only changes within one domain
- 🤔 Adding fields to existing forms (no business logic changes)
- 🤔 Styling adjustments that don't affect behavior

### **Key Investigation Questions**
- ❓ **Data Flow**: Where does data come from and where does it go?
- ❓ **Domain Coordination**: Which mediators need involvement?
- ❓ **Error Handling**: What happens when things go wrong?
- ❓ **User Experience**: How does this fit existing patterns?
- ❓ **Future Extensibility**: What might we need to add later?
- ❓ **Data Integrity**: How do we prevent corruption and loss?

**🎯 Key Insight**: Have your "lessons learned session" BEFORE you code, not after you ship!

---

## 🚀 SUCCESS INDICATORS & WARNING SIGNS

### **✅ You're on the right track when:**
- New code follows domain patterns naturally
- Cross-domain communication works immediately  
- Dependency injection chains are complete and acyclic
- No mixed old/new patterns exist
- Build succeeds and features work without "quirks"
- Application starts without "Unable to resolve service" errors

### **❌ Warning signs of trouble:**
- "Almost working" features that need constant tweaking
- Threading issues during cross-domain communication
- Confusion about which communication pattern to use
- Complex workarounds to make old patterns work with new ones
- **Circular dependency injection failures** - Services that need each other
- **"Unable to resolve service" runtime errors** - Broken DI registration chains

---

## 🏗️ DOMAIN ORGANIZATION & MIGRATION PATTERNS

### **Domain File Structure Standards**
```
MVVM/
├── Domains/
│   ├── {DomainName}/
│   │   ├── ViewModels/          [Domain ViewModels]
│   │   ├── Views/               [Domain-specific views]
│   │   ├── Mediators/           [Domain coordination]
│   │   ├── Services/            [Domain services]
│   │   └── Events/              [Domain events]
│   └── [Other domains]/
├── ViewModels/                  [Shared/general ViewModels]
├── Models/                      [Shared models]
└── Views/                       [General views]
```

### **Naming Conventions**
- **Domain ViewModels**: `{Domain}_{Component}VM.cs`
- **Domain Views**: `{Domain}_{Purpose}View.xaml`  
- **Namespaces**: `TestCaseEditorApp.MVVM.Domains.{Domain}.ViewModels`
- **Events**: `{Domain}Events.{EventName}`

### **ViewModel Migration Risk Mitigation**

#### **High Priority Risks & Solutions**
| **Risk** | **Mitigation Strategy** | **Validation** |
|----------|------------------------|----------------|
| **XAML Binding Failures** | Systematic namespace updates | Build + runtime testing |
| **DataTemplate Resolution** | Verify ResourceDictionary registration | Test view rendering |
| **Performance Regression** | Monitor after each migration | Performance testing |
| **Namespace Conflicts** | Update using statements methodically | Build validation |

#### **Migration Checklist**
- [ ] File moved to correct domain folder
- [ ] Namespace updated to domain pattern
- [ ] Using statements updated in dependent files
- [ ] DataTemplate registration updated
- [ ] Build succeeds without warnings
- [ ] Runtime testing confirms view renders
- [ ] No "Unable to resolve service" errors

---

## 🔄 CROSS-DOMAIN WORKFLOW PATTERNS

### **File Import Cross-Domain Flow**
```
📁 User Action (Any Domain)
│
├── 📡 **OpenProject/WorkspaceManagement Domain**
│   ├── Handle file dialog
│   ├── BroadcastToAllDomains(ImportRequirementsRequest)
│   └── Set IsAppendMode flag
│
└── 👂 **Requirements Domain**
    ├── Receive via HandleBroadcastNotification
    ├── Process requirements with scrubber service
    ├── Append vs Replace logic based on mode
    └── Publish domain-specific events
```

### **Service Integration vs Disconnected Creation**

| **❌ Disconnected Anti-Pattern** | **✅ Integrated Pattern** |
|-----------------------------------|---------------------------|
| Create service but don't use in workflow | Integrate service into actual import flow |
| Build infrastructure without coordination | Connect via mediator communication |
| Multiple UI entry points | Single entry point with domain coordination |
| Service location pattern | Constructor injection with mediator flow |

---

## 🔗 JAMA IMPORT IMPLEMENTATION PATTERN

### **Jama Connect Service Architecture**

The **JamaConnectService** implements a robust import workflow with OAuth authentication, steel trap validation, and comprehensive error handling.

#### **🏗️ Implementation Chain**
```
🌐 Jama Import Workflow
│
├── 🔐 **Authentication**
│   ├── OAuth 2.0 with client credentials flow
│   ├── FromConfiguration() factory pattern for settings
│   ├── Steel trap validation on token response
│   └── Bearer token automatic header injection
│
├── 📋 **Requirements Import**
│   ├── Fetch project details and item types
│   ├── Recursive requirement retrieval with parent-child relationships
│   ├── Field mapping and data transformation
│   └── Comprehensive error handling and logging
│
└── 🚨 **Steel Trap Validation** (Critical Pattern)
    ├── Validate response structure before processing
    ├── Log detailed failure information for debugging
    ├── Fail fast on malformed data
    └── Prevent runtime errors with comprehensive checks
```

#### **⭐ Steel Trap Pattern - Validation Best Practice**
```csharp
// ✅ CORRECT - Steel trap validation pattern
public async Task<bool> AuthenticateAsync()
{
    // ... API call logic ...
    
    try
    {
        var tokenResponse = JsonSerializer.Deserialize<OAuthTokenResponse>(content);
        
        // 🚨 STEEL TRAP: Validate token response structure
        if (tokenResponse == null)
        {
            TestCaseEditorApp.Services.Logging.Log.ValidationFailure(
                "OAuth token deserialization", 
                "Returned null - check OAuthTokenResponse JsonPropertyName attributes");
            return false;
        }
        
        if (!tokenResponse.IsValid)
        {
            TestCaseEditorApp.Services.Logging.Log.ValidationFailure(
                "OAuth token response", 
                $"AccessToken: '{tokenResponse.AccessToken ?? "NULL"}', Raw response: {content}");
            return false;
        }
        
        // Success: Token validated and ready to use
        _accessToken = tokenResponse.AccessToken;
        TestCaseEditorApp.Services.Logging.Log.Info("[JamaConnect] ✅ OAuth steel trap validation passed!");
        return true;
    }
    catch (Exception ex)
    {
        TestCaseEditorApp.Services.Logging.Log.Exception(ex, "[JamaConnect] Failed to deserialize OAuth response");
        TestCaseEditorApp.Services.Logging.Log.Error("[JamaConnect] 🚨 STEEL TRAP: Check OAuthTokenResponse class structure!");
        return false;
    }
}
```

#### **🎯 Steel Trap Guidelines**

**When to Use Steel Trap Validation:**
- ✅ External API response processing (JSON deserialization)
- ✅ Authentication token validation
- ✅ Complex object construction from external data
- ✅ Any scenario where malformed data could cause runtime failures

**Steel Trap Implementation Rules:**
1. **Validate Early**: Check object structure immediately after deserialization
2. **Log Diagnostics**: Use `Log.ValidationFailure()` with context and details
3. **Fail Fast**: Return false/throw immediately on validation failure
4. **Provide Context**: Include raw response data in failure logs
5. **Success Confirmation**: Log successful validation for debugging

#### **🔄 Jama Import Service Registration**
```csharp
// App.xaml.cs - External service registration
services.AddSingleton<JamaConnectService>(provider =>
{
    var jamaConnectService = JamaConnectService.FromConfiguration();
    return jamaConnectService;
});
```

#### **🌐 Cross-Domain Import Flow**
```
📋 Jama Requirements Import
│
├── 🎯 **UI Trigger** (Any Domain)
│   └── User clicks "Import from Jama"
│
├── 📡 **OpenProject/WorkspaceManagement Domain**
│   ├── JamaConnectService.AuthenticateAsync()
│   ├── JamaConnectService.FetchProjectRequirementsAsync(projectId)
│   ├── Transform Jama items → Workspace.Requirements
│   ├── Set workspace.ImportSource = "Jama"
│   └── BroadcastToAllDomains(RequirementsImported)
│
└── 👂 **Requirements Domain**
    ├── Receive RequirementsImported event
    ├── Update mediator Requirements collection
    ├── Trigger view refresh via domain events
    └── ViewConfigurationService routes to appropriate MainViewModel
```

#### **🔧 Implementation Files**
- **Service**: [Services/JamaConnectService.cs](Services/JamaConnectService.cs) 
- **Interface**: [Services/IJamaConnectService.cs](Services/IJamaConnectService.cs)
- **Models**: [MVVM/Models/Jama/](MVVM/Models/Jama/) (JamaProject, JamaItem, etc.)
- **Configuration**: [Config/defaults.catalog.template.json](Config/defaults.catalog.template.json) (Jama settings)

#### **📊 Steel Trap Validation Benefits**

| **Without Steel Trap** | **With Steel Trap** |
|------------------------|---------------------|
| Runtime NullReferenceException | Immediate validation failure with context |
| Silent property access failures | Explicit "AccessToken: NULL" logging |
| Unclear JSON structure issues | "Check OAuthTokenResponse class structure" guidance |
| Generic deserialization errors | Specific validation failure categories |

---

### **Cross-Domain Communication Workflow Template**
```csharp
// ✅ CORRECT: Initiating Domain
public async Task TriggerCrossDomainWorkflow()
{
    // 1. Handle local domain concerns first
    var localResult = await ProcessLocalLogic();
    
    // 2. Broadcast to all domains with complete data
    BroadcastToAllDomains(new WorkflowRequest 
    { 
        Data = localResult, 
        Mode = DetectedMode,
        CorrelationId = Guid.NewGuid() 
    });
}

// ✅ CORRECT: Receiving Domain
public void HandleBroadcastNotification(object notification)
{
    switch (notification)
    {
        case WorkflowRequest request:
            // 3. Process in receiving domain context
            ProcessWorkflow(request.Data, request.Mode);
            // 4. Publish domain-specific completion events
            PublishEvent(new WorkflowCompleted { CorrelationId = request.CorrelationId });
            break;
    }
}
```

---

## 🎨 UI MODERNIZATION PATTERNS

### **Extract → Design → Create → Preserve Methodology**

#### **UI Refactoring Decision Tree**
```
🤔 Should I modernize this UI component?

├── Is it hardcoded and repetitive?
│   ├── ✅ Extract patterns → Design data models → Create templates
│   └── ❌ Keep existing if working well
│
├── Does it need to be reusable?
│   ├── ✅ Data-driven approach with templates
│   └── ❌ Targeted improvement only
│
└── Can I preserve exact behavior?
    ├── ✅ Proceed with modernization
    └── ❌ Fix specific issues only
```

#### **Data-Driven vs Hardcoded Transformation**

| **Before (Hardcoded)** | **After (Data-Driven)** |
|------------------------|-------------------------|
| Conditional XAML with Id-based visibility | Clean data models + templates |
| Duplicate UI patterns across components | Reusable templates with data binding |
| Hard to maintain/extend | Declarative configuration |
| Mixed presentation/logic | Separated concerns |

### **Template Design Principles**
- **Exact styling match**: No visual regression allowed
- **Behavioral preservation**: All interactions work identically
- **Reusability**: Templates work across different contexts
- **Clean data binding**: No complex conditional logic in templates

---

## 🗂️ CROSS-DOMAIN WORKSPACE ACCESS PATTERN

### **IWorkspaceContext Service - Centralized Workspace Management**

The **IWorkspaceContext** service provides clean, cached workspace access across all domains, eliminating complex dependency chains and service locator anti-patterns.

#### **⭐ Purpose & Benefits**
- **Centralized Access**: Single source for workspace data across all domains
- **Performance**: Cached workspace with file change monitoring
- **Clean Dependencies**: Simple constructor injection replaces complex mediator chains
- **Thread Safety**: Proper locking and change notifications
- **Architectural Compliance**: Eliminates service locator anti-patterns

#### **🔄 Implementation Pattern**
```csharp
// ✅ CORRECT - Clean constructor injection
public class RequirementsMediator : BaseDomainMediator<RequirementsEvents>
{
    private readonly IWorkspaceContext _workspaceContext;
    
    public RequirementsMediator(
        ILogger<RequirementsMediator> logger,
        IDomainUICoordinator uiCoordinator,
        IRequirementService requirementService,
        IWorkspaceContext workspaceContext) // Simple injection
        : base(logger, uiCoordinator, "Requirements")
    {
        _workspaceContext = workspaceContext ?? throw new ArgumentNullException(nameof(workspaceContext));
    }
    
    public bool IsJamaDataSource()
    {
        var workspace = _workspaceContext.CurrentWorkspace;
        return !string.IsNullOrEmpty(workspace?.ImportSource) && 
               string.Equals(workspace.ImportSource, "Jama", StringComparison.OrdinalIgnoreCase);
    }
}
```

#### **❌ Anti-Pattern Replaced**
```csharp
// ❌ OLD - Complex dependency chain with service locator
public bool IsJamaDataSource()
{
    // Complex: INewProjectMediator → GetCurrentWorkspaceInfo() → file loading → JSON parsing
    var workspaceInfo = _workspaceManagementMediator.GetCurrentWorkspaceInfo();
    if (workspaceInfo == null) return false;
    
    Workspace? currentWorkspace = null;
    try
    {
        if (File.Exists(workspaceInfo.Path))
        {
            var jsonContent = File.ReadAllText(workspaceInfo.Path);
            currentWorkspace = JsonSerializer.Deserialize<Workspace>(jsonContent);
        }
    }
    catch (Exception ex) { /* error handling */ }
    
    return string.Equals(currentWorkspace?.ImportSource, "Jama", StringComparison.OrdinalIgnoreCase);
}
```

#### **🏗️ Service Registration Pattern**
```csharp
// App.xaml.cs - Core services section
services.AddSingleton<IPersistenceService, JsonPersistenceService>();
services.AddSingleton<IWorkspaceValidationService, WorkspaceValidationService>();
services.AddSingleton<IWorkspaceContext, WorkspaceContextService>(); // Add after validation service
```

#### **📋 Service Lifetime Guidelines**

| **Lifetime** | **Use For** | **Rationale** | **Example** |
|--------------|-------------|---------------|-------------|
| **Singleton** | Stateful services, caches, shared resources | Single instance across app, maintains state | `IWorkspaceContext`, `IPersistenceService` |
| **Transient** | ViewModels, stateless services | New instance per injection, no shared state | ViewModels, lightweight services |
| **Scoped** | Request-bound services | Per-request lifetime (not commonly used in WPF) | Web API scenarios only |

**🎯 Key Rules:**
- ✅ **ViewModels**: Always `AddTransient` - each workspace/view gets fresh instance
- ✅ **Mediators**: Always `AddSingleton` - domain coordination requires shared state
- ✅ **Context Services**: Always `AddSingleton` - shared workspace state and caching
- ✅ **Stateless Utilities**: `AddTransient` - no shared state needed

#### **🔍 Interface Definition**
```csharp
public interface IWorkspaceContext
{
    /// <summary>Current workspace (cached with file monitoring)</summary>
    Workspace? CurrentWorkspace { get; }
    
    /// <summary>Fired when workspace changes (file updates or external changes)</summary>
    event EventHandler<WorkspaceChangedEventArgs>? WorkspaceChanged;
    
    /// <summary>Force refresh from file system</summary>
    Task RefreshAsync();
    
    /// <summary>Notify of external workspace changes</summary>
    void NotifyWorkspaceChanged();
}
```

#### **✅ Usage Guidelines**

**When to Use IWorkspaceContext:**
- ✅ Any cross-domain workspace data access
- ✅ ImportSource checking for view routing
- ✅ Workspace metadata access (project name, file paths, etc.)
- ✅ Eliminating complex dependency chains for simple workspace access

**When NOT to Use:**
- ❌ Workspace modification operations (use INewProjectMediator for writes)
- ❌ File I/O operations beyond workspace reading  
- ❌ Complex workspace validation (use IWorkspaceValidationService)

#### **🔄 IWorkspaceContext vs INewProjectMediator Boundaries**

| **Operation** | **Use Service** | **Rationale** |
|---------------|-----------------|---------------|
| **Read workspace data** | `IWorkspaceContext.CurrentWorkspace` | Cached, optimized for frequent access |
| **Check ImportSource** | `IWorkspaceContext.CurrentWorkspace.ImportSource` | Simple property access |
| **Create new workspace** | `INewProjectMediator.CreateWorkspace()` | Write operation requiring validation |
| **Save workspace changes** | `INewProjectMediator.SaveWorkspace()` | Write operation with file I/O |
| **Import requirements** | `INewProjectMediator` → `IWorkspaceContext.NotifyWorkspaceChanged()` | Write then notify cache |

**🎯 Pattern**: Use IWorkspaceContext for **reading**, INewProjectMediator for **writing** + cache notification

#### **🎯 Architectural Impact**

| **Before IWorkspaceContext** | **After IWorkspaceContext** |
|------------------------------|----------------------------|
| Complex dependency chain: Domain → INewProjectMediator → GetCurrentWorkspaceInfo() → file operations | Simple injection: Domain → IWorkspaceContext → CurrentWorkspace |
| Service locator anti-pattern: `App.ServiceProvider?.GetService<T>()` | Constructor injection: Clean DI pattern |
| Multiple file reads for same data | Single cached instance with change monitoring |
| 24-line IsJamaDataSource() method with error handling | 8-line method with clean logic |
| Cross-domain complexity for simple data access | Dedicated service for common pattern |

#### **🔧 Implementation Files**
- **Interface**: [Services/IWorkspaceContext.cs](Services/IWorkspaceContext.cs)
- **Implementation**: [Services/WorkspaceContextService.cs](Services/WorkspaceContextService.cs) 
- **Registration**: [App.xaml.cs](App.xaml.cs) (line ~71)
- **Usage Example**: [MVVM/Domains/Requirements/Mediators/RequirementsMediator.cs](MVVM/Domains/Requirements/Mediators/RequirementsMediator.cs) (IsJamaDataSource method)

---

## 🤝 SERVICE COORDINATION PATTERNS

### **Smart Service Selection with Fallback**
```csharp
// ✅ CORRECT: Intelligent service coordination
public class SmartWorkflowService
{
    public async Task<WorkflowResult> ProcessAsync(WorkflowInput input)
    {
        // 1. Analyze input to determine optimal strategy
        var analysis = await _analyzer.AnalyzeAsync(input);
        
        // 2. Select primary service based on analysis
        var primaryService = _serviceSelector.GetOptimalService(analysis);
        
        // 3. Attempt primary processing
        var result = await primaryService.ProcessAsync(input);
        
        // 4. Fallback if primary fails
        if (!result.IsSuccess && _fallbackService != null)
        {
            result = await _fallbackService.ProcessAsync(input);
            result.Method = "Fallback";
        }
        
        return result;
    }
}
```

### **Error Message Transformation**

| **❌ Cryptic Messages** | **✅ Actionable Guidance** |
|-------------------------|-----------------------------|
| "0 requirements found" | "Found 15 requirement IDs in Word document. Use 'Import from Word' option." |
| "Import failed" | "Document format not recognized. Here's how to prepare your file..." |
| "Validation error" | "Missing requirement IDs. Expected format: PROJ-REQ_RC-001" |
| "Service unavailable" | "LLM service not responding. Try again or use offline mode." |

#### **Actionable Error Message Template**
```csharp
// ✅ CORRECT: Rich error information
public class ServiceResult<T>
{
    public bool IsSuccess { get; set; }
    public T Data { get; set; }
    public string UserFriendlyMessage { get; set; }  // What happened
    public string GuidanceMessage { get; set; }      // What to do about it
    public List<string> TroubleshootingSteps { get; set; }  // How to fix it
    public string TechnicalDetails { get; set; }     // For logging/support
}
```

---

## 🔥 ANTI-PATTERN DETECTION (Immediate Red Flags)

### **STOP ✋ If You See These Patterns:**

| **❌ Red Flag** | **🚨 Why Wrong** | **✅ Correct Pattern** |
|-----------------|------------------|------------------------|
| `ViewModel.Property = otherViewModel.Property` | Cross-ViewModel coupling | `mediator.State` → both ViewModels listen to events |
| `Subscribe<OtherDomainEvent>()` | Cross-domain subscription | Use `BroadcastToAllDomains()` + local subscription |
| `new SomeService()` in ViewModel | Missing dependency injection | Constructor injection only |
| `UpdateSaveStatus(mediator)` | ViewModel managing foreign state | ViewModel reflects own mediator state |
| UI properties in events | UI concerns in domain events | Domain data only in events |

### **🚨 CRITICAL: Architecture Migration "Fix vs. Delete" Anti-Pattern**
**STOP ✋ Delete Old Code Instead of Fixing Old Code to Work with New Architecture**

| **❌ Wrong Approach** | **🚨 Why Wrong** | **✅ Correct Pattern** |
|----------------------|------------------|------------------------|
| Make `Requirements_NavigationVM` work with shared system | Hybrid architecture - confusing patterns | Delete `Requirements_NavigationVM`, use only `NavigationViewModel` |
| Fix legacy methods to support new ViewModels | Multiple code paths for same function | Delete legacy methods entirely |
| Update old integration points to bridge architectures | Complexity, build failures, technical debt | Replace old integration with clean new implementation |
| Keep both old and new implementations | Developers confused which pattern to follow | Single architectural pattern across codebase |

**🎯 Core Principle**: 
> **When changing foundational patterns, DELETE the old implementation entirely rather than trying to FIX it to work with the new pattern.**  
> Architecture evolution fails when you maintain dual patterns instead of clean cut-overs.

**🚨 Common Failure Pattern:**
```
❌ 1. Implement new shared NavigationViewModel
❌ 2. Try to make Requirements_NavigationViewModel work with shared system  
❌ 3. Update references to bridge old and new
❌ 4. Get compilation errors from hybrid architecture
❌ 5. Keep "fixing" integration points
❌ 6. End up with confusing hybrid mess
```

**✅ Correct Migration Pattern:**
```
✅ 1. Implement new shared NavigationViewModel
✅ 2. DELETE Requirements_NavigationViewModel entirely  
✅ 3. DELETE all references to old ViewModels
✅ 4. UPDATE only integration points to use new architecture
✅ 5. Clean build with pure new architecture
```

**🎯 Build Success Indicators:**
- ✅ **Old code completely removed** (no dead files)
- ✅ **New code is the only option** (no pattern confusion)
- ✅ **Integration points have clear targets** (no bridging logic)
- ✅ **Clean compilation** (no hybrid conflicts)
- ✅ **Single architectural pattern** (consistent codebase)

### **🚨 CRITICAL: LLM Response Post-Processing Anti-Pattern**
**STOP ✋ Do NOT Post-Process LLM Responses - Fix the Prompt Instead**

| **❌ Wrong Approach** | **🚨 Why Wrong** | **✅ Correct Pattern** |
|----------------------|------------------|------------------------|
| Parser adds "smart fixes" to responses | App restructuring LLM data | LLM generates exact format needed |
| `ConvertFixToPastTense(fix)` in parser | Post-processing logic in parser | Prompt instructs LLM to use correct tense |
| `GenerateSmartFix()` when parsing | App inventing missing data | LLM provides complete response or uses `[brackets]` |
| Complex parsing with data manipulation | Parser doing data transformation | Simple extraction - parser just maps to objects |

**🎯 Core Principle**: 
> **LLM must generate responses in the exact format needed - parser only extracts/maps data.**  
> If parsing is complex or "fixing" responses → Fix the prompt, not the parser.  
> **"Garbage in, garbage out"** - Make input right, not output smart.

**✅ Correct Pattern:**
```csharp
// Simple extraction - LLM provides properly formatted responses
string fix = "";
if (fixPart.ToUpper().StartsWith("FIX:"))
{
    fix = fixPart.Substring(4).Trim(); // Just extract, no manipulation
}
```

### **STOP ✋ If Message Contains:**
- View names, control names, XAML references
- "Navigate to", "Select item", "Focus on"  
- UI coordinates, scroll positions, indices
- Dialog/window instructions

### **🚨 CRITICAL: Duplicate ViewModel Anti-Pattern**
**STOP ✋ Before Creating New ViewModels - Check for Existing Functionality**

| **❌ Common Mistake** | **🔍 How to Detect** | **✅ Correct Action** |
|----------------------|---------------------|---------------------|
| Creating `WorkspaceManagementViewModel` | Domain already has `WorkspaceProjectViewModel` | Use existing ViewModel - don't duplicate |
| DI registration fails with CS0246 | Type not found despite correct namespace | Check if ViewModel should exist at all |
| Multiple ViewModels per domain | `grep -r "ViewModel" MVVM/Domains/{Domain}/ViewModels/` | One focused ViewModel per domain concern |
| Disabled methods with TODO warnings | Methods contain `architectural violation removed` | Delete the entire ViewModel - it's a duplicate |
| Factory creates wrong ViewModel | Factory method exists but targets wrong class | Update factory to use correct existing ViewModel |

**🎯 Prevention Rule**: 
> **ALWAYS** audit existing ViewModels in target domain BEFORE creating new ones.  
> 95% of "new" ViewModels are duplicates of existing functionality.  
> Use `list_dir MVVM/Domains/{DomainName}/ViewModels/` first!

---

## 🎯 IMPLEMENTATION TEMPLATES

### **Template: ViewModel State Update**
```csharp
// ✅ CORRECT - ViewModel reflects mediator state
public class MyViewModel : BaseDomainViewModel
{
    private bool _isDirty;
    public bool IsDirty 
    { 
        get => _isDirty;
        set => SetProperty(ref _isDirty, value);
    }

    // Listen to mediator state changes
    private void OnWorkflowStateChanged(WorkflowStateChanged e)
    {
        if (e.PropertyName == nameof(IMediator.IsDirty))
        {
            IsDirty = (bool)e.NewValue;
        }
    }
}
```

### **Template: Mediator State Management**
```csharp
// ✅ CORRECT - Mediator owns state, broadcasts changes
// Example pattern for any domain mediator
public class RequirementsMediator : BaseDomainMediator<RequirementsEvents>
{
    private bool _isDirty;
    public bool IsDirty
    {
        get => _isDirty;
        set
        {
            if (_isDirty != value)
            {
                _isDirty = value;
                PublishEvent(new WorkflowStateChanged 
                { 
                    PropertyName = nameof(IsDirty), 
                    NewValue = value 
                });
            }
        }
    }
}
```

### **Template: Cross-Domain Communication**
```csharp
// ✅ CORRECT - Broadcast to all domains
mediator.BroadcastToAllDomains(new ProjectOpened 
{ 
    ProjectName = projectName, 
    FilePath = filePath 
});

// ✅ CORRECT - Handle in receiving domain
public void HandleBroadcastNotification(object notification)
{
    switch (notification)
    {
        case ProjectOpened e:
            UpdateProjectContext(e.ProjectName, e.FilePath);
            break;
    }
}
```

---

## ?? WPF BINDING REFRESH PATTERN (CRITICAL)

### **The Problem**
When updating an [ObservableProperty] to a new value that is the SAME object reference (not a new instance), WPF's binding system doesn't detect the property change. All converters and dependent bindings continue using the stale cached value.

**Example:**
`csharp
// ? DOES NOT WORK - Same object reference, no UI refresh
CurrentRequirement = eventData.Requirement;  // Still stale in UI
`

### **The Solution**
Force a property change notification by setting to 
ull first, then to the new value. This makes WPF re-evaluate all bindings, converters, and dependent properties.

**Pattern:**
`csharp
// ? CORRECT - Force binding refresh
CurrentRequirement = null;              // Triggers change notification
CurrentRequirement = eventData.Requirement;  // Triggers second change notification
UpdateRequirementState();               // Refresh dependent UI state
`

### **When This Happens**
- ? Data is updated in the model (e.g., 
equirement.Description changed)
- ? Event fires with the updated object
- ? ViewModel receives the event
- ? BUT: ViewModel already holds a reference to that same object
- ? Setting to the same reference = no change notification fired
- ? UI continues showing stale/old data
- ?? Users see the commit/update didn't work

### **Real Example: Requirement Update Commit**
`csharp
private void OnRequirementUpdated(RequirementsEvents.RequirementUpdated eventData)
{
    if (eventData.Requirement?.GlobalId == CurrentRequirement?.GlobalId)
    {
        // ? CORRECT - Force WPF to refresh all bindings to this object
        CurrentRequirement = null;
        CurrentRequirement = eventData.Requirement;
        UpdateRequirementState();
        
        _logger.LogInformation(""Requirement display refreshed for {GlobalId}"", 
            eventData.Requirement.GlobalId);
    }
}
`

### **Why This Works**
1. CurrentRequirement = null ? All bindings receive 
ull, UI clears
2. CurrentRequirement = eventData.Requirement ? All bindings receive the object reference again
3. WPF sees this as two separate property changes
4. All converters re-run with fresh data
5. All dependent bindings re-evaluate
6. UI displays updated values

### **Common Binding Scenarios Affected**
- Converters (e.g., RequirementContentConverter) operating on the property
- Nested property bindings (e.g., {Binding CurrentRequirement.Description})
- ItemsControl ItemsSource bindings with converters
- Any UpdateLayout() or InvalidateVisual() dependency on the property
