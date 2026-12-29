import {ChangeDetectionStrategy, Component, computed, input, linkedSignal, output} from '@angular/core';
import {environment} from "@env/environment";
import {resolveCoverUrl} from "@mnema/_directives/cover.directive";

@Component({
  selector: 'app-image',
  templateUrl: './image.component.html',
  styleUrl: './image.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImageComponent {
  readonly src = input<string | null | undefined>();
  readonly title = input<string | null | undefined>();
  readonly alt = input('');
  readonly icon = input('fa fa-book');

  readonly errorLoad = output<void>();

  private readonly primaryUrl = computed(() => resolveCoverUrl(this.src()));
  private readonly fallbackUrl = computed(() => {
    const title = this.title()?.trim();
    return title ? `${environment.apiUrl}proxy/fallback?title=${encodeURIComponent(title)}` : null;
  });

  private readonly primaryFailed = linkedSignal({source: this.primaryUrl, computation: () => false});
  private readonly fallbackFailed = linkedSignal({source: this.fallbackUrl, computation: () => false});

  private readonly usesPrimary = computed(() => !!this.primaryUrl() && !this.primaryFailed());

  protected readonly currentUrl = computed(() => {
    if (this.usesPrimary()) return this.primaryUrl();

    return this.fallbackFailed() ? null : this.fallbackUrl();
  });

  protected readonly loaded = linkedSignal({source: this.currentUrl, computation: () => false});

  protected onError() {
    if (this.usesPrimary()) {
      this.primaryFailed.set(true);
      this.errorLoad.emit();
      return;
    }

    this.fallbackFailed.set(true);
  }
}
