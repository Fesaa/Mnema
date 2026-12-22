import {HttpClient, HttpContext} from "@angular/common/http";
import {inject, Injectable} from '@angular/core';
import {environment} from "@env/environment";
import {SKIP_ERROR_TOAST} from "@mnema/_interceptors/error-handler.interceptor";
import {ReleaseProfile, ReleaseProfileTestResult, TestReleaseProfile} from "@mnema/_models/settings/release-profile";

@Injectable({
  providedIn: 'root'
})
export class ReleaseProfileService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl + 'ReleaseProfiles';

  getProfiles() {
    return this.httpClient.get<ReleaseProfile[]>(this.baseUrl);
  }

  save(profile: ReleaseProfile) {
    return this.httpClient.post<string>(this.baseUrl, profile);
  }

  delete(id: string) {
    return this.httpClient.delete(`${this.baseUrl}/${id}`);
  }

  /** Runs while typing, the caller shows the errors */
  test(request: TestReleaseProfile) {
    return this.httpClient.post<ReleaseProfileTestResult>(`${this.baseUrl}/test`, request, {
      context: new HttpContext().set(SKIP_ERROR_TOAST, true),
    });
  }

  getKnownGroups() {
    return this.httpClient.get<string[]>(`${this.baseUrl}/groups`);
  }
}
