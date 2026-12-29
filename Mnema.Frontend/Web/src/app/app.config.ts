import {
  ApplicationConfig,
  importProvidersFrom,
  inject,
  isDevMode,
  provideAppInitializer,
  provideZonelessChangeDetection
} from '@angular/core';
import {provideRouter, withComponentInputBinding} from '@angular/router';

import {routes} from './app.routes';
import {provideHttpClient, withInterceptors, withXhr} from "@angular/common/http";
import {BrowserAnimationsModule} from "@angular/platform-browser/animations";
import {APP_BASE_HREF, CommonModule, PlatformLocation} from "@angular/common";
import {ContentTitlePipe} from "./_pipes/content-title.pipe";
import {provideAnimationsAsync} from '@angular/platform-browser/animations/async';
import {ProviderNamePipe} from "./_pipes/provider-name.pipe";
import {SubscriptionExternalUrlPipe} from "./_pipes/subscription-external-url.pipe";
import {provideTransloco, TranslocoService} from "@jsverse/transloco";
import {TranslocoLoaderImpl} from "./_services/transloco-loader";
import {NavService} from "./_services/nav.service";
import {catchError, filter, firstValueFrom, of, switchMap, tap} from "rxjs";
import {PageService} from "./_services/page.service";
import {RolePipe} from "./_pipes/role.pipe";
import {errorHandlerInterceptor} from "./_interceptors/error-handler.interceptor";
import {SettingsService} from "@mnema/_services/settings.service";
import {provideRetoast} from "ngx-retoast";
import {COMMAND_SOURCES} from './command-palette/command-source';
import {ButtonGroupCommandSource} from './command-palette/sources/button-group.command-source';
import {MonitoredSeriesCommandSource} from './command-palette/sources/monitored-series.command-source';
import {PageSearchCommandSource} from './command-palette/sources/page-search.command-source';
import {MetadataSearchCommandSource} from './command-palette/sources/metadata-search.command-source';
import {FORM_COMPONENTS} from './generic-form/form-component';
import {ImageFallbackStylePickerComponent} from './settings/settings/_components/image-fallback-style-picker/image-fallback-style-picker.component';

function getBaseHref(platformLocation: PlatformLocation): string {
  return platformLocation.getBaseHrefFromDOM();
}

async function loadLanguage() {
  const settingService = inject(SettingsService);
  const transloco = inject(TranslocoService);

  const lang = await firstValueFrom(settingService.getLanguage().pipe(catchError(() => of('en'))));

  transloco.setAvailableLangs([...new Set(['en', lang])]);
  transloco.setActiveLang(lang);
  document.documentElement.lang = lang;

  await firstValueFrom(transloco.load(lang), {defaultValue: null}).catch(() => null);
}

function initilizer() {
  const navService = inject(NavService);
  const pageService = inject(PageService);
  const settingService = inject(SettingsService);

  return firstValueFrom(settingService.checkServerSetup().pipe(
    filter(b => b),
    switchMap(() => settingService.checkIsAuthenticated()),
    filter(b => b),
    switchMap(() => settingService.getConfig()),
    switchMap(() => pageService.refreshPages()),
    tap(() => navService.setNavVisibility(true))
  ), { defaultValue: null }).then(() => void 0);
}

export const appConfig: ApplicationConfig = {
  providers: [
    CommonModule,
    ContentTitlePipe,
    ProviderNamePipe,
    RolePipe,
    SubscriptionExternalUrlPipe,

    {provide: COMMAND_SOURCES, useClass: ButtonGroupCommandSource, multi: true},
    {provide: COMMAND_SOURCES, useClass: MonitoredSeriesCommandSource, multi: true},
    {provide: COMMAND_SOURCES, useClass: PageSearchCommandSource, multi: true},
    {provide: COMMAND_SOURCES, useClass: MetadataSearchCommandSource, multi: true},

    {provide: FORM_COMPONENTS, useValue: {key: 'image-fallback-style', component: ImageFallbackStylePickerComponent}, multi: true},

    importProvidersFrom(BrowserAnimationsModule), provideAnimationsAsync(),
    provideZonelessChangeDetection(),
    provideRouter(routes, withComponentInputBinding()),

    provideHttpClient(withXhr(), withInterceptors([errorHandlerInterceptor])),

    provideRetoast({
      positionClass: 'toast-top-right',
      preventDuplicates: true,
      duration: 5000
    }),
    provideTransloco({
      config: {
        availableLangs: ['en'],
        defaultLang: 'en',
        fallbackLang: 'en',
        missingHandler: {
          useFallbackTranslation: true,
          allowEmpty: true,
        },
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
      },
      loader: TranslocoLoaderImpl,
    }),
    {
      provide: APP_BASE_HREF,
      useFactory: getBaseHref,
      deps: [PlatformLocation]
    },
    provideAppInitializer(() => loadLanguage()),
    provideAppInitializer(() => initilizer()),
  ]
};
