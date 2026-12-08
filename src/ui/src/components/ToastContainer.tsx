import React from 'react';
import { ToastMessage } from '../types/studio';
import { WindowCloseIcon } from './Icons';

interface ToastContainerProps {
  toasts: ToastMessage[];
  onDismiss: (id: string) => void;
}

export const ToastContainer: React.FC<ToastContainerProps> = ({ toasts, onDismiss }) => {
  if (toasts.length === 0) return null;

  return (
    <div className="toast-stack" aria-live="polite" aria-atomic="false">
      {toasts.map((t) => (
        <div key={t.id} className={`toast-item toast-${t.level}`} role="status">
          <div className="toast-indicator" aria-hidden="true" />
          <div className="toast-body">
            <div className="toast-title">{t.title}</div>
            <div className="toast-message">{t.message}</div>
          </div>
          <button
            type="button"
            className="toast-close"
            onClick={() => onDismiss(t.id)}
            aria-label={`Dismiss ${t.title}`}
          >
            <WindowCloseIcon size={10} />
          </button>
        </div>
      ))}
    </div>
  );
};
