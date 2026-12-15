import {
  BeakerIcon,
  BuildingOffice2Icon,
  CubeIcon,
} from '@heroicons/react/24/outline';
import { Link } from '@tanstack/react-router';
import type { DirectoryResource } from '@/queries/resources.ts';

const kindIcons: Record<string, typeof BuildingOffice2Icon> = {
  bench: BeakerIcon,
  equipment: CubeIcon,
  room: BuildingOffice2Icon,
};

const kindLabels: Record<string, string> = {
  bench: 'Bench',
  equipment: 'Equipment',
  room: 'Room',
};

export function ResourceCard({ resource }: { resource: DirectoryResource }) {
  const Icon = Object.hasOwn(kindIcons, resource.category)
    ? kindIcons[resource.category]
    : CubeIcon;

  return (
    <article className="flex h-full flex-col rounded-sm border border-base-300 bg-base-200 p-5 shadow-sm">
      <div className="flex items-center gap-3">
        <div>
          <p className="text-xs font-semibold tracking-wide text-base-content/70 uppercase">
            {Object.hasOwn(kindLabels, resource.category)
              ? kindLabels[resource.category]
              : resource.category}
          </p>
          <h3 className="font-semibold text-primary">{resource.name}</h3>
        </div>
        <Icon
          aria-hidden="true"
          className="ml-auto h-5 w-5 shrink-0 text-primary"
        />
      </div>

      <p className="mt-4 flex-1 text-sm leading-6 text-base-content/75">
        {resource.description}
      </p>

      <dl className="mt-5 space-y-2 border-t border-base-300 pt-4 text-sm">
        <div className="flex justify-between gap-4">
          <dt className="text-sm font-normal text-base-content/75">Location</dt>
          <dd className="text-right text-base font-normal text-base-content">
            {resource.building}
            {resource.parentName ? ` · ${resource.parentName}` : ''}
          </dd>
        </div>
        {resource.capacity && (
          <div className="flex justify-between gap-4">
            <dt className="text-sm font-normal text-base-content/75">
              Capacity
            </dt>
            <dd className="text-base font-normal text-base-content">
              {resource.capacity}{' '}
              {resource.capacity === 1 ? 'person' : 'people'}
            </dd>
          </div>
        )}
      </dl>

      <div className="flex items-center justify-between gap-3 pt-5">
        <div className="flex flex-wrap gap-1.5">
          {!resource.isReservable && (
            <span className="badge badge-soft badge-neutral badge-sm">
              Reserve child resources
            </span>
          )}
          {resource.requiresApproval && (
            <span className="badge badge-soft badge-neutral badge-sm">
              Approval needed
            </span>
          )}
        </div>
        <Link
          className="btn btn-primary btn-sm"
          params={{ resourceId: String(resource.id) }}
          to="/temp/resources/$resourceId"
        >
          {resource.isReservable ? 'Reserve' : 'View resource'}
        </Link>
      </div>
    </article>
  );
}
