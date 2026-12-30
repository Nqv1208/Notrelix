export interface GovernanceRole {
  id: string;
  workspaceId: string;
  name: string;
  permissions: string[];
  memberCount: number;
}

export interface GovernancePermission {
  id: string;
  resource: string;
  action: string;
  description: string;
}
