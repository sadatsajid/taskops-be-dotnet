namespace TaskOps.Application.Modules.Issues;

public enum IssueFailure
{
    None = 0,
    Forbidden = 1,
    NotFound = 2,
    ProjectNotFound = 3,
    AssigneeNotOrganizationMember = 4,
    IssueNumberConflict = 5
}
