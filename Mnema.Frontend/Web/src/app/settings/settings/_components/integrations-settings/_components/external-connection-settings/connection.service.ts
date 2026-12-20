import {inject, Injectable} from '@angular/core';
import {HttpClient} from "@angular/common/http";
import {environment} from "@env/environment";
import {PagedList} from "@mnema/_models/common/paged-list";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {map} from "rxjs";
import {Connection, ConnectionType} from "@mnema/_models/integrations/connection";

@Injectable({
  providedIn: 'root',
})
export class ConnectionService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl;

  getConnections(pageNumber: number, pageSize: number) {
    return this.httpClient.get<PagedList<Connection>>(this.baseUrl + `Connection?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  getConnectionForm(type: ConnectionType) {
    return this.httpClient.get<FormDefinition>(this.baseUrl + `Connection/form?type=${type}`);
  }

  updateConnection(connection: Connection) {
    return this.httpClient.post(this.baseUrl + `Connection`, connection);
  }

  deleteConnection(id: string) {
    return this.httpClient.delete(this.baseUrl + `Connection/${id}`);
  }

  existsForType(type: ConnectionType) {
    return this.httpClient.get(this.baseUrl + `Connection/exists?type=${type}`, { responseType: 'text' }).pipe(
      map(response => response === 'true')
    );
  }


}
