import {inject, Injectable} from '@angular/core';
import {HttpClient} from "@angular/common/http";
import {environment} from "@env/environment";
import {FormControlDefinition, FormDefinition} from "@mnema/_models/generic-form/form";
import {of, tap} from "rxjs";
import {Provider} from "@mnema/_models/downloads/page";
import {MetadataProvider} from "@mnema/_models/monitored-series/metadata";
import {ConnectionType} from "@mnema/_models/integrations/connection";
import {IntegrationType} from "@mnema/_models/integrations/integration";

@Injectable({
  providedIn: 'root',
})
export class FormService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl + 'Form/'

  private readonly cache = new Map<string, unknown>();

  getMetadataProviderSettingsForm(metadataProvider: MetadataProvider) {
    return this.getForm(`metadata-provider-settings?metadataProvider=${metadataProvider}`);
  }

  getProviderSettingsForm(provider: Provider) {
    return this.getForm(`provider-settings?provider=${provider}`);
  }

  getPreferencesForm() {
    return this.getForm('preferences');
  }

  getServerSettingsForm() {
    return this.getForm('server-settings');
  }

  getEditFileMetadataForm() {
    return this.getForm('edit-file-metadata');
  }

  getMonitoredSeriesForm() {
    return this.getForm('monitored-series');
  }

  getMonitoredSeriesMetadataForm(provider: Provider) {
    return this.getForm(`monitored-series-metadata?provider=${provider}`);
  }

  getConnectionForm(type: ConnectionType) {
    return this.getForm(`connection?type=${type}`);
  }

  getIntegrationForm(type: IntegrationType) {
    return this.getForm(`integration?type=${type}`);
  }

  /**
   * Never cached, the options are loaded from the integration (i.e. libraries in Kavita)
   */
  getIntegrationImportForm(type: IntegrationType) {
    return this.httpClient.get<FormDefinition>(this.baseUrl + `integration-import?type=${type}`);
  }

  getAuthKeyForm() {
    return this.getForm('auth-key');
  }

  getDownloadForm() {
    return this.getForm('download');
  }

  getDownloadMetadata(provider: Provider) {
    return this.getCached<FormControlDefinition[]>(`download-metadata?provider=${provider}`);
  }

  private getForm(endpoint: string) {
    return this.getCached<FormDefinition>(endpoint);
  }

  private getCached<T>(endpoint: string) {
    if (this.cache.has(endpoint)) {
      return of(this.cache.get(endpoint) as T);
    }

    return this.httpClient.get<T>(this.baseUrl + endpoint).pipe(
      tap(response => {
        if (environment.production)
          this.cache.set(endpoint, response);
      })
    );
  }

}
