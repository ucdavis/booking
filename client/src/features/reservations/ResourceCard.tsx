import {
  BeakerIcon,
  BuildingOffice2Icon,
  CubeIcon,
} from '@heroicons/react/24/outline';
import { Link } from '@tanstack/react-router';
import {
  resourceKindLabels,
  type Resource,
  type ResourceKind,
} from './catalog.ts';

const kindIcons: Record<ResourceKind, typeof BuildingOffice2Icon> = {
  bench: BeakerIcon,
  equipment: CubeIcon,
  room: BuildingOffice2Icon,
};

export function ResourceCard({ resource }: { resource: Resource }) {
  const Icon = Object.hasOwn(kindIcons, resource.kind)
    ? kindIcons[resource.kind]
    : BuildingOffice2Icon;

  return (
    <article className="flex h-full flex-col rounded-sm border border-base-300 bg-base-200 p-5 shadow-sm">
      <div className="flex items-center gap-3">
        <div>
          <p className="text-xs font-semibold tracking-wide text-base-content/60 uppercase">
            {Object.hasOwn(resourceKindLabels, resource.kind)
              ? resourceKindLabels[resource.kind]
              : resource.kind}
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
        <div className="flex justify-between gap-4">
          <dt className="text-sm font-normal text-base-content/75">
            Next opening
          </dt>
          <dd className="text-right text-base-content/75 text-base font-normal">
            Availability not checked
          </dd>
        </div>
      </dl>

      <div className="flex items-center justify-between gap-3 pt-5">
        <div className="flex flex-wrap gap-1.5">
          {resource.reservationMode === 'child-resources' && (
            <span className="badge badge-neutral badge-sm">
              Reserve by bench
            </span>
          )}
          {resource.requiresApproval && (
            <span className="badge badge-neutral badge-sm">
              Approval needed
            </span>
          )}
        </div>
        <Link
          className="btn btn-primary btn-sm"
          params={{ resourceId: String(resource.id) }}
          to="/temp/resources/$resourceId"
        >
          Reserve
        </Link>
      </div>
    </article>
  );
}
