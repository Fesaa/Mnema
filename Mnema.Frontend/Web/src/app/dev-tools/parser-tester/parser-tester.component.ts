import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {JsonPipe} from '@angular/common';
import {ParseResult} from '@mnema/_models/downloads/parse-result';
import {ParserService} from '@mnema/_services/parser.service';
import {SettingSelectComponent} from "@mnema/shared/form/setting-enum-select/setting-select.component";
import {ContentFormat} from "@mnema/_models/monitored-series/monitored-series";

@Component({
  selector: 'app-parser-tester',
  standalone: true,
  imports: [
    SettingSelectComponent,
    JsonPipe
  ],
  templateUrl: './parser-tester.component.html',
  styleUrl: './parser-tester.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ParserTesterComponent {

  private readonly parserService = inject(ParserService);

  protected readonly contentFormats: { label: string; value: ContentFormat }[] = (
    Object.keys(ContentFormat).filter(k => isNaN(Number(k))) as (keyof typeof ContentFormat)[]
  ).map(name => ({label: name, value: ContentFormat[name]}));

  protected readonly query = signal('');
  protected readonly selectedFormat = signal<ContentFormat | null>(ContentFormat.Manga);

  protected readonly result = signal<ParseResult | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly loading = signal(false);

  protected parse(): void {
    const format = this.selectedFormat();
    if (!this.query().trim() || format === null) {
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    this.result.set(null);

    this.parserService.testParse(this.query(), format).subscribe({
      next: res => {
        this.result.set(res);
        this.loading.set(false);
      },
      error: err => {
        this.error.set(err?.error?.message ?? err?.message ?? 'Parse request failed');
        this.loading.set(false);
      }
    });
  }
}
