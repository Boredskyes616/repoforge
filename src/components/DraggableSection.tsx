import { useRef, type DragEvent, type KeyboardEvent, type ReactNode } from 'react';
import type { SectionId } from '../types';
import { ChevronDownIcon, ChevronRightIcon, GripVerticalIcon } from './Icons';

interface DraggableSectionProps {
  id: SectionId;
  title: string;
  description: string;
  icon: ReactNode;
  expanded: boolean;
  onToggleExpand: () => void;
  headerActions?: ReactNode;
  isDragging: boolean;
  dropPosition: 'before' | 'after' | null;
  onDragStartSection: (id: SectionId) => void;
  onDragOverSection: (id: SectionId, position: 'before' | 'after') => void;
  onDropOnSection: (targetId: SectionId, position: 'before' | 'after') => void;
  onDragEndSection: () => void;
  onKeyboardMove: (id: SectionId, direction: -1 | 1) => void;
  children: ReactNode;
}

export function DraggableSection({
  id,
  title,
  description,
  icon,
  expanded,
  onToggleExpand,
  headerActions,
  isDragging,
  dropPosition,
  onDragStartSection,
  onDragOverSection,
  onDropOnSection,
  onDragEndSection,
  onKeyboardMove,
  children,
}: DraggableSectionProps) {
  const slotRef = useRef<HTMLDivElement | null>(null);
  const cardRef = useRef<HTMLElement | null>(null);
  const allowDragRef = useRef(false);

  const computeDropPosition = (event: DragEvent<HTMLDivElement>): 'before' | 'after' => {
    const el = slotRef.current;
    if (!el) return 'after';
    const rect = el.getBoundingClientRect();
    return event.clientY < rect.top + rect.height / 2 ? 'before' : 'after';
  };

  const handleHeaderPointerDown = () => {
    allowDragRef.current = true;
  };

  const handleHeaderPointerUp = () => {
    allowDragRef.current = false;
  };

  const handleDragStart = (event: DragEvent<HTMLDivElement>) => {
    if (!allowDragRef.current) {
      event.preventDefault();
      return;
    }
    event.dataTransfer.effectAllowed = 'move';
    event.dataTransfer.setData('text/plain', id);
    if (cardRef.current) {
      event.dataTransfer.setDragImage(cardRef.current, 28, 24);
    }
    onDragStartSection(id);
  };

  const handleDragOver = (event: DragEvent<HTMLDivElement>) => {
    event.preventDefault();
    event.dataTransfer.dropEffect = 'move';
    const pos = computeDropPosition(event);
    onDragOverSection(id, pos);
  };

  const handleDrop = (event: DragEvent<HTMLDivElement>) => {
    event.preventDefault();
    const pos = computeDropPosition(event);
    onDropOnSection(id, pos);
  };

  const handleDragEnd = () => {
    allowDragRef.current = false;
    onDragEndSection();
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (event.altKey && event.key === 'ArrowUp') {
      event.preventDefault();
      onKeyboardMove(id, -1);
    } else if (event.altKey && event.key === 'ArrowDown') {
      event.preventDefault();
      onKeyboardMove(id, 1);
    }
  };

  return (
    <div
      ref={slotRef}
      className="section-slot"
      onDragOver={handleDragOver}
      onDrop={handleDrop}
    >
      {dropPosition === 'before' && (
        <div className="section-drop-indicator section-drop-indicator--before" aria-hidden="true" />
      )}

      <section
        ref={cardRef}
        className={`section-card${expanded ? ' section-card--expanded' : ''}${
          isDragging ? ' section-card--dragging' : ''
        }`}
        aria-label={title}
      >
        <div
          className="section-header"
          draggable
          onPointerDown={handleHeaderPointerDown}
          onPointerUp={handleHeaderPointerUp}
          onDragStart={handleDragStart}
          onDragEnd={handleDragEnd}
        >
          <div className="section-header-left">
            <button
              type="button"
              className="drag-handle"
              title={`Drag to reorder ${title} (or press Alt+Arrow Up/Down)`}
              aria-label={`Reorder ${title} section`}
              onKeyDown={handleKeyDown}
              onPointerDown={(e) => {
                e.stopPropagation();
                allowDragRef.current = true;
              }}
            >
              <GripVerticalIcon size={15} />
            </button>

            <span className="section-icon">{icon}</span>

            <div className="section-heading-group">
              <h2 className="section-title">{title}</h2>
              <p className="section-description">{description}</p>
            </div>
          </div>

          <div
            className="section-header-right"
            onPointerDown={(e) => {
              e.stopPropagation();
              allowDragRef.current = false;
            }}
          >
            {headerActions}
            <button
              type="button"
              className="collapse-btn"
              aria-expanded={expanded}
              aria-label={`${expanded ? 'Collapse' : 'Expand'} ${title}`}
              onClick={onToggleExpand}
            >
              {expanded ? <ChevronDownIcon size={16} /> : <ChevronRightIcon size={16} />}
            </button>
          </div>
        </div>

        {expanded && <div className="section-body">{children}</div>}
      </section>

      {dropPosition === 'after' && (
        <div className="section-drop-indicator section-drop-indicator--after" aria-hidden="true" />
      )}
    </div>
  );
}
