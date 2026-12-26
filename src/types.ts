export type SectionId =
  | 'repository'
  | 'configuration'
  | 'options'
  | 'output'
  | 'activity';

export interface SdkInfo {
  version: string;
  path: string;
}

export interface DetectedPlan {
  kind: string;
  name: string;
  description: string;
}

export interface LogEntry {
  id: number;
  timestamp: string;
  message: string;
  isError: boolean;
}

export interface DialogState {
  title: string;
  message: string;
  tone: 'info' | 'warning' | 'error' | 'success';
}

export interface StreamEvent {
  type: 'log' | 'status' | 'done' | 'error' | 'cancelled';
  message: string;
  isError?: boolean;
  timestamp: string;
  detectedPlan?: DetectedPlan;
  artifactCount?: number;
  artifactSizeBytes?: number;
  outputLabel?: string;
}

export interface CompletedBuildInfo {
  id: string;
  outputLabel: string;
  artifactCount: number;
  artifactSizeBytes: number;
}

export type BuildState = 'idle' | 'running' | 'succeeded' | 'failed' | 'cancelled';
