import {
  ArrowLeftIcon,
  CheckCircleIcon,
  ExclamationCircleIcon,
  ExclamationTriangleIcon,
  InformationCircleIcon,
  PlusIcon,
} from '@heroicons/react/24/outline';
import { createFileRoute, Link } from '@tanstack/react-router';
import type { ReactNode } from 'react';

const colors = [
  {
    badge: 'badge-primary',
    button: 'btn-primary',
    label: 'Primary',
    swatch: 'bg-primary text-primary-content',
    token: 'primary',
    usage: 'Page titles and main actions',
  },
  {
    badge: 'badge-secondary',
    button: 'btn-secondary',
    label: 'Secondary',
    swatch: 'bg-secondary text-secondary-content',
    token: 'secondary',
    usage: 'Secondary emphasis',
  },
  {
    badge: 'badge-accent',
    button: 'btn-accent',
    label: 'Accent',
    swatch: 'bg-accent text-accent-content',
    token: 'accent',
    usage: 'Accent emphasis',
  },
  {
    badge: 'badge-neutral',
    button: 'btn-neutral',
    label: 'Neutral',
    swatch: 'bg-neutral text-neutral-content',
    token: 'neutral',
    usage: 'Inactive states and neutral labels',
  },
  {
    badge: 'badge-info',
    button: 'btn-info',
    label: 'Info',
    swatch: 'bg-info text-info-content',
    token: 'info',
    usage: 'Informational messages',
  },
  {
    badge: 'badge-success',
    button: 'btn-success',
    label: 'Success',
    swatch: 'bg-success text-success-content',
    token: 'success',
    usage: 'Active states and completed actions',
  },
  {
    badge: 'badge-warning',
    button: 'btn-warning',
    label: 'Warning',
    swatch: 'bg-warning text-warning-content',
    token: 'warning',
    usage: 'Settings that need attention',
  },
  {
    badge: 'badge-error',
    button: 'btn-error',
    label: 'Error',
    swatch: 'bg-error text-error-content',
    token: 'error',
    usage: 'Errors and destructive actions',
  },
];

const surfaces = [
  { className: 'bg-base-100', label: 'Page background', token: 'base-100' },
  { className: 'bg-base-200', label: 'Cards and sections', token: 'base-200' },
  {
    className: 'bg-base-300',
    label: 'Borders and dividers',
    token: 'base-300',
  },
  {
    className: 'bg-base-content',
    label: 'Content text',
    token: 'base-content',
  },
];

const textStyles = [
  {
    className: 'text-3xl font-semibold tracking-tight text-primary sm:text-4xl',
    label: 'Page title',
    sample: 'Site administration',
  },
  {
    className: 'text-2xl font-semibold text-primary',
    label: 'Section title',
    sample: 'Resource templates',
  },
  {
    className: 'text-xl font-semibold text-primary',
    label: 'Card title',
    sample: 'Attached spaces',
  },
  {
    className: 'text-base text-base-content',
    label: 'Body text · 100%',
    sample: 'Manage your team’s resources and reservations.',
  },
  {
    className: 'text-sm font-semibold text-base-content',
    label: 'Form label',
    sample: 'Resource name',
  },
  {
    className: 'text-sm text-base-content/85',
    label: 'Supporting text · 85%',
    sample: 'Choose a space to see the resources available there.',
  },
  {
    className: 'text-sm text-base-content/70',
    label: 'Muted text · 70%',
    sample: 'Optional details help your team identify this resource.',
  },
  {
    className: 'text-sm text-error',
    label: 'Field validation',
    sample: 'Enter a resource name.',
  },
];

const alerts = [
  {
    className: 'alert-info',
    Icon: InformationCircleIcon,
    label: 'Info',
    message: 'Choose a space before adding a resource.',
    title: 'Before you begin',
  },
  {
    className: 'alert-success',
    Icon: CheckCircleIcon,
    label: 'Success',
    message: 'Your changes have been saved.',
    title: 'Settings updated',
  },
  {
    className: 'alert-warning',
    Icon: ExclamationTriangleIcon,
    label: 'Warning',
    message: 'This space is inactive. Activate it before creating resources.',
    title: 'Action needed',
  },
  {
    className: 'alert-error',
    Icon: ExclamationCircleIcon,
    label: 'Error',
    message: 'We could not save your changes. Please try again.',
    title: 'Unable to save',
  },
];

const proximaNovaFaces = [
  { className: 'font-thin', label: 'Thin' },
  { className: 'font-thin italic', label: 'Thin italic' },
  { className: 'font-light', label: 'Light' },
  { className: 'font-light italic', label: 'Light italic' },
  { className: 'font-normal', label: 'Regular' },
  { className: 'font-normal italic', label: 'Regular italic' },
  { className: 'font-medium', label: 'Medium' },
  { className: 'font-medium italic', label: 'Medium italic' },
  { className: 'font-semibold', label: 'Semibold' },
  { className: 'font-semibold italic', label: 'Semibold italic' },
  { className: 'font-bold', label: 'Bold' },
  { className: 'font-bold italic', label: 'Bold italic' },
  { className: 'font-extrabold', label: 'Extra bold' },
  { className: 'font-extrabold italic', label: 'Extra bold italic' },
];

const sections = [
  { id: 'colors', label: 'Colors' },
  { id: 'typography', label: 'Typography' },
  { id: 'buttons', label: 'Buttons' },
  { id: 'badges', label: 'Badges' },
  { id: 'alerts', label: 'Alerts' },
  { id: 'forms', label: 'Form controls' },
  { id: 'cards-and-tables', label: 'Cards and tables' },
];

export const Route = createFileRoute('/(authenticated)/styles')({
  component: StylesPage,
});

function StyleSection({
  children,
  description,
  id,
  title,
}: {
  children: ReactNode;
  description: ReactNode;
  id: string;
  title: string;
}) {
  return (
    <section aria-labelledby={id} className="space-y-6">
      <div>
        <h2 className="scroll-mt-6 text-2xl font-semibold text-primary" id={id}>
          {title}
        </h2>
        <p className="mt-2 text-base-content/85">{description}</p>
      </div>
      {children}
    </section>
  );
}

function StylesPage() {
  return (
    <main className="content-container py-4 text-base-content sm:py-8">
      <nav
        aria-label="Breadcrumb"
        className="mb-5 text-sm text-base-content/70"
      >
        <Link className="link link-hover" to="/temp">
          Home
        </Link>{' '}
        <span aria-hidden="true">/</span>{' '}
        <span aria-current="page">Styles</span>
      </nav>
      <h1 className="text-3xl font-semibold tracking-tight text-primary sm:text-4xl">
        Styles
      </h1>
      <p className="mt-3 max-w-3xl text-lg text-base-content/85">
        The colors, typography, and components used throughout Booking. These
        examples use the current theme and shared styles.
      </p>
      <nav
        aria-label="Style sections"
        className="mt-6 flex flex-wrap gap-x-6 gap-y-3 border-b border-base-300 pb-6 text-sm"
      >
        {sections.map(({ id, label }) => (
          <Link className="link link-hover" hash={id} key={id} to="/styles">
            {label}
          </Link>
        ))}
      </nav>
      <div className="mt-10 space-y-12">
        <StyleSection
          description="Each swatch pairs a theme color with its matching content color."
          id="colors"
          title="Colors"
        >
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            {colors.map(({ label, swatch, token, usage }) => (
              <article
                className="overflow-hidden rounded-sm border border-base-300 bg-base-200 shadow-sm"
                key={token}
              >
                <div
                  className={`flex h-24 items-center justify-center font-semibold ${swatch}`}
                >
                  Content text
                </div>
                <div className="space-y-2 p-4">
                  <h3 className="font-semibold">{label}</h3>
                  <p className="text-sm text-base-content/85">{usage}</p>
                  <p className="break-words text-xs text-base-content/70">
                    <code>{token}</code> / <code>{token}-content</code>
                  </p>
                </div>
              </article>
            ))}
          </div>
          <div>
            <h3 className="text-lg font-semibold">Surfaces and content</h3>
            <div className="mt-3 grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
              {surfaces.map(({ className, label, token }) => (
                <div className="flex items-center gap-3" key={token}>
                  <span
                    aria-hidden="true"
                    className={`h-14 w-14 shrink-0 rounded-sm border border-base-300 ${className}`}
                  />
                  <div>
                    <p className="font-semibold">{label}</p>
                    <code className="text-sm text-base-content/70">
                      {token}
                    </code>
                  </div>
                </div>
              ))}
            </div>
          </div>
        </StyleSection>

        <StyleSection
          description="Proxima Nova is the main font. Headings and labels use semibold; body text uses regular weight."
          id="typography"
          title="Typography"
        >
          <div className="divide-y divide-base-300 rounded-sm border border-base-300 bg-base-200 px-5 shadow-sm sm:px-6">
            {textStyles.map(({ className, label, sample }) => (
              <div
                className="grid gap-3 py-5 md:grid-cols-[14rem_minmax(0,1fr)]"
                key={label}
              >
                <div>
                  <p className="text-sm font-semibold">{label}</p>
                  <code className="mt-1 block text-xs text-base-content/70">
                    {className}
                  </code>
                </div>
                <p className={className}>{sample}</p>
              </div>
            ))}
            <div className="grid gap-3 py-5 md:grid-cols-[14rem_minmax(0,1fr)]">
              <div>
                <p className="text-sm font-semibold">Text link</p>
                <code className="text-xs text-base-content/70">
                  link link-hover
                </code>
              </div>
              <p>
                <Link className="link link-hover" to="/temp/resources">
                  Browse available resources
                </Link>
              </p>
            </div>
          </div>
          <details className="rounded-sm border border-base-300 bg-base-200 p-5 shadow-sm sm:p-6">
            <summary className="cursor-pointer font-semibold">
              Font previews
            </summary>
            <div className="mt-5 grid gap-5 sm:grid-cols-2 xl:grid-cols-3">
              {proximaNovaFaces.map(({ className, label }) => (
                <div className="min-w-0" key={label}>
                  <p className="text-sm text-base-content/70">
                    Proxima Nova {label}
                  </p>
                  <p className={`mt-1 font-sans text-2xl ${className}`}>
                    Aggies lead the way
                  </p>
                </div>
              ))}
            </div>
            <div className="mt-6 border-t border-base-300 pt-5">
              <p className="text-sm text-base-content/70">
                Ryman display · font-display
              </p>
              <p className="mt-2 font-display text-4xl sm:text-5xl">
                Aggies lead the way
              </p>
            </div>
          </details>
        </StyleSection>

        <StyleSection
          description="Solid buttons use each theme color’s content pairing."
          id="buttons"
          title="Buttons"
        >
          <div className="rounded-sm border border-base-300 bg-base-200 p-5 shadow-sm sm:p-6">
            <div className="grid gap-5 sm:grid-cols-3 lg:grid-cols-5">
              <div className="space-y-2">
                <button className="btn" type="button">
                  Default
                </button>
                <code className="block text-xs text-base-content/70">btn</code>
              </div>
              {colors.map(({ button, label }) => (
                <div className="space-y-2" key={label}>
                  <button className={`btn ${button}`} type="button">
                    {label}
                  </button>
                  <code className="block text-xs text-base-content/70">
                    btn {button}
                  </code>
                </div>
              ))}
            </div>
            <div className="mt-6 flex flex-wrap gap-3 border-t border-base-300 pt-6">
              <button className="btn btn-outline" type="button">
                Outline
              </button>
              <button className="btn btn-ghost" type="button">
                Ghost
              </button>
              <button
                className="btn btn-outline btn-error btn-sm"
                type="button"
              >
                Remove
              </button>
              <button className="btn btn-primary" type="button">
                <PlusIcon aria-hidden="true" className="h-5 w-5" />
                Add resource
              </button>
              <button className="btn btn-outline" type="button">
                <ArrowLeftIcon aria-hidden="true" className="h-5 w-5" />
                Back to resources
              </button>
              <button className="btn" disabled type="button">
                Disabled
              </button>
            </div>
          </div>
        </StyleSection>

        <StyleSection
          description={
            <>
              All badges use <code>badge-soft</code> with{' '}
              <code>base-content</code> text.
            </>
          }
          id="badges"
          title="Badges"
        >
          <div className="rounded-sm border border-base-300 bg-base-200 p-5 shadow-sm sm:p-6">
            <div className="grid gap-5 sm:grid-cols-3 lg:grid-cols-5">
              <div className="space-y-2">
                <span className="badge badge-soft">Default</span>
                <code className="block text-xs text-base-content/70">
                  badge badge-soft
                </code>
              </div>
              {colors.map(({ badge, label }) => (
                <div className="space-y-2" key={label}>
                  <span className={`badge badge-soft ${badge}`}>{label}</span>
                  <code className="block text-xs text-base-content/70">
                    {badge}
                  </code>
                </div>
              ))}
            </div>
            <div className="mt-6 flex flex-wrap items-center gap-4 border-t border-base-300 pt-6">
              <span className="badge badge-soft badge-success badge-sm">
                Active · small
              </span>
              <span className="badge badge-soft badge-neutral">
                Inactive · default
              </span>
              <span className="badge badge-soft badge-warning badge-lg">
                Pending · large
              </span>
            </div>
          </div>
        </StyleSection>

        <StyleSection
          description={
            <>
              All alerts use <code>alert-soft</code>. Text and icons inherit{' '}
              <code>base-content</code>; the background carries the status
              color.
            </>
          }
          id="alerts"
          title="Alerts"
        >
          <div className="grid gap-5 lg:grid-cols-2">
            {alerts.map(({ className, Icon, label, message, title }) => (
              <div className="space-y-2" key={label}>
                <code className="text-xs text-base-content/70">
                  alert alert-soft {className}
                </code>
                <div className={`alert alert-soft ${className}`}>
                  <Icon aria-hidden="true" className="h-6 w-6 shrink-0" />
                  <div>
                    <h3 className="font-semibold">{title}</h3>
                    <p className="mt-1">{message}</p>
                  </div>
                </div>
              </div>
            ))}
          </div>
        </StyleSection>

        <StyleSection
          description="Labels use base-content. Help text sits below the control, with validation errors beside the field that needs attention."
          id="forms"
          title="Form controls"
        >
          <div className="grid gap-6 rounded-sm border border-base-300 bg-base-200 p-5 shadow-sm sm:p-6 md:grid-cols-2">
            <div>
              <label
                className="mb-2 block text-sm font-semibold"
                htmlFor="styles-name"
              >
                Resource name
              </label>
              <input
                aria-describedby="styles-name-help"
                className="input input-bordered w-full"
                defaultValue="Conference room"
                id="styles-name"
                type="text"
              />
              <p
                className="mt-2 text-sm text-base-content/70"
                id="styles-name-help"
              >
                Choose a name your team will recognize.
              </p>
            </div>
            <div>
              <label
                className="mb-2 block text-sm font-semibold"
                htmlFor="styles-space"
              >
                Space
              </label>
              <select
                className="select select-bordered w-full"
                defaultValue="resnick"
                id="styles-space"
              >
                <option value="resnick">
                  Resnick Agricultural Innovation Research Center
                </option>
                <option value="other">Another space</option>
              </select>
            </div>
            <div>
              <label
                className="mb-2 block text-sm font-semibold"
                htmlFor="styles-error"
              >
                Required name
              </label>
              <input
                aria-describedby="styles-error-message"
                aria-invalid="true"
                className="input input-bordered input-error w-full"
                id="styles-error"
                placeholder="Enter a name"
                type="text"
              />
              <p className="mt-2 text-sm text-error" id="styles-error-message">
                Enter a resource name.
              </p>
            </div>
            <div>
              <label
                className="mb-2 block text-sm font-semibold"
                htmlFor="styles-disabled"
              >
                Disabled field
              </label>
              <input
                className="input input-bordered w-full"
                defaultValue="Read only while inactive"
                disabled
                id="styles-disabled"
                type="text"
              />
            </div>
            <div>
              <label
                className="mb-2 block text-sm font-semibold"
                htmlFor="styles-description"
              >
                Description
              </label>
              <textarea
                className="textarea textarea-bordered w-full"
                defaultValue="A shared space for team meetings."
                id="styles-description"
                rows={3}
              />
            </div>
            <div className="space-y-5">
              <label
                className="flex items-center gap-3 text-sm"
                htmlFor="styles-checkbox"
              >
                <input
                  className="checkbox checkbox-primary"
                  defaultChecked
                  id="styles-checkbox"
                  type="checkbox"
                />
                Requires approval
              </label>
              <fieldset className="space-y-3">
                <legend className="mb-2 text-sm font-semibold">
                  Booking access
                </legend>
                <label
                  className="flex items-center gap-3 text-sm"
                  htmlFor="styles-team-access"
                >
                  <input
                    className="radio radio-primary"
                    defaultChecked
                    id="styles-team-access"
                    name="styles-access"
                    type="radio"
                    value="team"
                  />
                  Team members
                </label>
                <label
                  className="flex items-center gap-3 text-sm"
                  htmlFor="styles-admin-access"
                >
                  <input
                    className="radio radio-primary"
                    id="styles-admin-access"
                    name="styles-access"
                    type="radio"
                    value="admin"
                  />
                  Administrators only
                </label>
              </fieldset>
            </div>
          </div>
        </StyleSection>

        <StyleSection
          description="Content sections use base-200, a base-300 border, a small radius, and a subtle shadow."
          id="cards-and-tables"
          title="Cards and tables"
        >
          <article className="rounded-sm border border-base-300 bg-base-200 p-5 shadow-sm sm:p-6">
            <h3 className="text-xl font-semibold text-primary">Team details</h3>
            <dl className="mt-5 grid gap-5 sm:grid-cols-3">
              <div>
                <dt className="text-sm text-base-content/70">Team name</dt>
                <dd className="mt-1 font-semibold">Teaching and research</dd>
              </div>
              <div>
                <dt className="text-sm text-base-content/70">Space</dt>
                <dd className="mt-1">Resnick Center</dd>
              </div>
              <div>
                <dt className="text-sm text-base-content/70">Status</dt>
                <dd className="mt-1">
                  <span className="badge badge-soft badge-success">Active</span>
                </dd>
              </div>
            </dl>
          </article>
          <div className="overflow-hidden rounded-sm border border-base-300 bg-base-200 shadow-sm">
            <div className="border-b border-base-300 p-5 sm:px-6">
              <h3 className="text-xl font-semibold text-primary">Resources</h3>
              <p className="mt-1 text-sm text-base-content/70">
                Example table with status badges and row actions.
              </p>
            </div>
            <div className="overflow-x-auto">
              <table className="table">
                <caption className="sr-only">Example resource table</caption>
                <thead className="text-base-content/85">
                  <tr>
                    <th scope="col">Resource</th>
                    <th scope="col">Space</th>
                    <th scope="col">Status</th>
                    <th className="text-right" scope="col">
                      Actions
                    </th>
                  </tr>
                </thead>
                <tbody>
                  <tr>
                    <td className="font-semibold">Conference room</td>
                    <td>Resnick Center</td>
                    <td>
                      <span className="badge badge-soft badge-success badge-sm">
                        Active
                      </span>
                    </td>
                    <td className="text-right">
                      <button
                        aria-label="Edit conference room example"
                        className="btn btn-outline btn-sm"
                        type="button"
                      >
                        Edit
                      </button>
                    </td>
                  </tr>
                  <tr>
                    <td className="font-semibold">Shared equipment</td>
                    <td>Resnick Center</td>
                    <td>
                      <span className="badge badge-soft badge-neutral badge-sm">
                        Inactive
                      </span>
                    </td>
                    <td className="text-right">
                      <button
                        aria-label="Edit shared equipment example"
                        className="btn btn-outline btn-sm"
                        type="button"
                      >
                        Edit
                      </button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
          </div>
        </StyleSection>
      </div>
    </main>
  );
}
