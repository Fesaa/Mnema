import {HttpContextToken, HttpErrorResponse, HttpInterceptorFn} from '@angular/common/http';
import {catchError} from "rxjs";
import {inject} from "@angular/core";
import {RetoastService} from "ngx-retoast";

/** For requests that show their own errors, being logged out is still handled */
export const SKIP_ERROR_TOAST = new HttpContextToken(() => false);

function parseBody(body: string) {
  try {
    const parsed = JSON.parse(body);
    return typeof parsed === 'object' ? parsed : {message: body};
  } catch {
    return {message: body};
  }
}

function withErrorMessage(err: HttpErrorResponse) {
  const body = typeof err.error === 'string' ? parseBody(err.error) : err.error;
  const validationErrors = Object.values(body?.errors ?? {}).flat().join(' ');

  return new HttpErrorResponse({
    error: {...body, message: body?.message || validationErrors || body?.title},
    headers: err.headers,
    status: err.status,
    statusText: err.statusText,
    url: err.url ?? undefined,
  });
}

export const errorHandlerInterceptor: HttpInterceptorFn = (req, next) => {
  const toastr = inject(RetoastService);

  return next(req).pipe(
    catchError(response => {
      const err = withErrorMessage(response);

      if (req.context.get(SKIP_ERROR_TOAST) && err.status !== 401) throw err;

      switch (err.status) {
        case 404:
          toastr.warning("Something was not found");
          break;
        case 403:
          toastr.error("You're not allowed to do this!");
          break
        case 400:
        case 500:
          console.error("Something went wrong: ", err.error.message, "\n", err.error.details)
          toastr.error(err.error.message ?? "Unknown error", "Something went wrong!");
          break;
        case 501:
          toastr.warning("Not implemented yet!", "The feature you're trying to use is not available yet");
          break;
        case 401:
          window.location.href = "/api/Auth/logout";
          break;
      }

      throw err;
    }),
  );
};
