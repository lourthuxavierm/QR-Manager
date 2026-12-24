import React, { type ReactNode } from 'react';
import WarningAmberRoundedIcon from '@mui/icons-material/WarningAmberRounded';
import { Box, Button } from '@mui/material';
import { ShellStatusView } from './ShellStatusView';

interface Props {
  children: ReactNode;
  scope?: 'app' | 'page';
  onReset?: () => void;
}

interface State {
  hasError: boolean;
}

export class AppErrorBoundary extends React.Component<Props, State> {
  public constructor(props: Props) {
    super(props);
    this.state = { hasError: false };
  }

  public static getDerivedStateFromError(): State {
    return { hasError: true };
  }

  public componentDidCatch(error: Error) {
    console.error('Unhandled UI error', error);
  }

  private handleReset = () => {
    this.setState({ hasError: false });
    this.props.onReset?.();
  };

  public render() {
    if (!this.state.hasError) {
      return this.props.children;
    }

    const isAppScope = this.props.scope === 'app';

    return (
      <ShellStatusView
        icon={<WarningAmberRoundedIcon color="warning" sx={{ fontSize: 44 }} />}
        eyebrow={isAppScope ? 'Application Error' : 'Page Error'}
        title={isAppScope ? 'The workspace shell failed to render.' : 'This page failed to render.'}
        description={isAppScope
          ? 'A shell-level UI exception interrupted the workspace. Reload the application to recover the session frame.'
          : 'A page-level UI exception interrupted this screen. You can retry this page or return to a stable destination.'}
        actions={(
          <Box sx={{ display: 'flex', flexDirection: { xs: 'column', sm: 'row' }, gap: 1.5 }}>
            <Button variant="contained" onClick={this.handleReset}>
              Try again
            </Button>
            <Button variant="outlined" onClick={() => window.location.assign(isAppScope ? '/' : window.location.pathname)}>
              {isAppScope ? 'Reload app' : 'Reload page'}
            </Button>
          </Box>
        )}
      />
    );
  }
}