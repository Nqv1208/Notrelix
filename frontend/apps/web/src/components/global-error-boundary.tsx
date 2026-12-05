import { Component, Fragment, type ReactNode, type ErrorInfo } from "react";
import { AlertTriangle } from "lucide-react";
import { Button } from "@notrelix/ui-web";
import { en, vi } from "./global-error-boundary.copy";

interface Props {
  children: ReactNode;
  telemetry?: {
    reportError(error: unknown, context?: Record<string, unknown>): void;
  };
  releaseSha?: string;
}

interface State {
  hasError: boolean;
  error: Error | null;
  /** Changes on every retry so the whole subtree below mounts again, with no state of the failed render. */
  attempt: number;
}

const isEnglish = () =>
  typeof document !== "undefined" &&
  document.documentElement.lang.toLowerCase().startsWith("en");

export class GlobalErrorBoundary extends Component<Props, State> {
  public override state: State = {
    hasError: false,
    error: null,
    attempt: 0,
  };

  public static getDerivedStateFromError(error: Error) {
    return { hasError: true, error };
  }

  public override componentDidCatch(error: Error, errorInfo: ErrorInfo) {
    this.props.telemetry?.reportError(error, {
      componentStack: errorInfo.componentStack,
      releaseSha: this.props.releaseSha ?? "unknown",
      route:
        typeof window !== "undefined" ? window.location.pathname : "unknown",
    });
  }

  private handleRetry = () => {
    this.setState((state) => ({
      hasError: false,
      error: null,
      attempt: state.attempt + 1,
    }));
  };

  public override render() {
    if (this.state.hasError) {
      const copy = isEnglish() ? en : vi;
      return (
        <div
          role="alert"
          className="min-h-screen flex items-center justify-center bg-background p-6"
        >
          <div className="max-w-md w-full p-6 border rounded-xl shadow-lg bg-card text-card-foreground space-y-4 text-center">
            <div className="mx-auto w-12 h-12 rounded-full bg-destructive/10 text-destructive flex items-center justify-center">
              <AlertTriangle aria-hidden="true" className="w-6 h-6" />
            </div>
            <h2 className="text-xl font-semibold tracking-tight">
              {copy.title}
            </h2>
            <p className="text-sm text-muted-foreground">{copy.description}</p>
            {this.state.error && (
              <pre className="text-xs bg-muted p-3 rounded-lg text-left overflow-auto max-h-32 font-mono">
                {import.meta.env.PROD
                  ? copy.redacted
                  : this.state.error.message}
              </pre>
            )}
            <Button
              type="button"
              onClick={this.handleRetry}
              className="w-full max-md:h-touch!"
            >
              {copy.retry}
            </Button>
          </div>
        </div>
      );
    }

    return <Fragment key={this.state.attempt}>{this.props.children}</Fragment>;
  }
}
