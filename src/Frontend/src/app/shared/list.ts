import { Component, computed, input } from '@angular/core';
import { ApiError } from '../core/api.service';
import { PagedList } from './paged-list';
import { PagerComponent } from './pager';

/**
 * Everything around the table of a PagedList: loading, failed with "Try again", empty, no match, and the pages.
 * The table is the content. Something to do when the list is empty goes in an element with `emptyAction`.
 */
@Component({
  selector: 'app-list',
  imports: [PagerComponent],
  template: `
    @if (error(); as message) {
      <div class="alert alert-error list-error" role="alert">
        <span>{{ message }}</span>
        <button type="button" class="btn-secondary btn-small" [disabled]="list().loading()" (click)="list().reload()">{{ list().loading() ? 'Trying…' : 'Try again' }}</button>
      </div>
    }
    @if (list().page(); as page) {
      @if (page.items.length > 0) {
        <div class="table-wrap" [class.is-loading]="list().loading()" [attr.aria-busy]="list().loading()"><ng-content /></div>
        <app-pager [page]="page" (pageChange)="list().go($event)" />
      } @else if (error()) {
        <!-- An older empty answer says nothing about now. -->
      } @else if (list().loading()) {
        <!-- The empty answer belongs to the previous filter. -->
        <div class="empty" role="status"><p>{{ loadingText() }}</p></div>
      } @else if (filtered()) {
        <div class="empty"><p>{{ noMatch() }}</p></div>
      } @else {
        <div class="empty"><p>{{ empty() }}</p><ng-content select="[emptyAction]" /></div>
      }
    } @else if (!error()) {
      <div class="empty" role="status"><p>{{ loadingText() }}</p></div>
    }
  `,
})
export class ListComponent {
  readonly list = input.required<PagedList<any, any>>();
  readonly empty = input.required<string>();
  readonly noMatch = input('Nothing matches these filters.');
  readonly loadingText = input('Loading…');

  protected readonly error = computed(() => {
    const error = this.list().error();
    return error === null ? null : ApiError.from(error).message;
  });
  protected readonly filtered = computed(() =>
    Object.values(this.list().filter()).some((value) => value !== null && value !== undefined && value !== ''),
  );
}
